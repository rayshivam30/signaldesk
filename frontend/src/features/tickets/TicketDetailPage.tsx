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
import { useDraft } from '@/hooks/useDraft'
import { apiClient } from '@/api/client'
import { AiPanel } from './AiPanel'
import { useAuthStore } from '@/stores/authStore'
import { useOrgStore } from '@/stores/orgStore'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'
import { attachmentsApi } from '@/api/attachments'

/** Returns true when an Axios error has HTTP status 409 Conflict. */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
const isConflict = (err: unknown) => (err as any)?.response?.status === 409

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const qc = useQueryClient()
  const { user } = useAuthStore()
  const { connectionState, typingAgent, setTyping, onlineAgentCount } = useTicketRealtime(id)

  const [msgType, setMsgType] = useState<MessageType>('AgentReply')
  const draft = useDraft(id + ':' + msgType)
  const { body: replyBody, setBody: setReplyBody } = draft
  const [source, setSource] = useState<{ run: string; body: string }>()
  const [version, setVersion] = useState<number>()
  const [activity, setActivity] = useState(false)
  const events = useQuery({
    queryKey: ['activity', id],
    enabled: activity,
    staleTime: 0,
    queryFn: () =>
      apiClient.get<Array<{ id: string; eventType: string; createdAt: string; payloadJson: string }>>(
        '/tickets/' + id + '/activity',
      ),
  })
  const [msgError, setMsgError] = useState('')
  const [conflictError, setConflictError] = useState(false)

  const [resolveOpen, setResolveOpen] = useState(false)
  const [escalateOpen, setEscalateOpen] = useState(false)
  const [reopenOpen, setReopenOpen] = useState(false)
  const [assignOpen, setAssignOpen] = useState(false)

  const {
    data: ticketData,
    isLoading,
    isError,
    refetch,
  } = useQuery({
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

  function refreshTicket() {
    void qc.invalidateQueries({ queryKey: ['tickets'] })
    void qc.invalidateQueries({ queryKey: ['activity', id] })
    void qc.invalidateQueries({ queryKey: ['ticket', id] })
  }

  const addMessage = useMutation({
    mutationFn: (data: { body: string; messageType: MessageType }) =>
      ticketsApi.addMessage(id!, data, draft.key),
    onSuccess: () => {
      if (source && msgType === 'AgentReply') {
        void apiClient
          .post('/tickets/' + id + '/ai-runs/' + source.run + '/feedback', {
            verdict: source.body === replyBody ? 'Sent' : 'Edited',
          })
          .catch(() => {})
        setSource(undefined)
      }
      setReplyBody('')
      setMsgError('')
      setConflictError(false)
      void qc.invalidateQueries({ queryKey: ['ticket-messages', id] })
      refreshTicket()
    },
    onError: (err) => {
      if (isConflict(err)) {
        setConflictError(true)
        return
      }
      setMsgError(getApiError(err))
    },
  })

  const startWork = useMutation({
    mutationFn: () => ticketsApi.start(id!, ticket?.version),
    onSuccess: () => {
      setConflictError(false)
      refreshTicket()
    },
    onError: (err) => {
      if (isConflict(err)) setConflictError(true)
    },
  })

  if (isLoading)
    return (
      <AppLayout>
        <PageSpinner />
      </AppLayout>
    )
  if (isError || !ticket)
    return (
      <AppLayout>
        <ErrorState onRetry={refetch} />
      </AppLayout>
    )

  const canStart = ticket.status === 'Open' || ticket.status === 'Assigned'
  const canReply = ticket.status !== 'Resolved' && ticket.status !== 'Closed'
  const canResolve =
    ticket.status === 'InProgress' || ticket.status === 'Escalated' || ticket.status === 'WaitingForCustomer'
  const canEscalate = ticket.status === 'InProgress'
  const canReopen = ticket.status === 'Resolved'
  const isAdmin = user?.role === 'OrganizationAdmin' || user?.role === 'SupportManager'

  return (
    <AppLayout connectionState={connectionState} onlineAgentCount={onlineAgentCount}>
      <div className="ticket-detail-layout">
        {/* Main Panel */}
        <div className="ticket-detail-main">
          {/* Header */}
          <div className="ticket-detail-header">
            <div className="ticket-heading-line">
              <button onClick={() => navigate('/tickets')} className="ticket-back-button">
                ←
              </button>
              <span className="ticket-number">#{ticket.ticketNumber}</span>
              <StatusBadge status={ticket.status} />
              <PriorityBadge priority={ticket.priority} />
            </div>
            <h1 className="ticket-detail-subject">{ticket.subject}</h1>
            <p className="ticket-description">
              {ticket.customerName} · {ticket.customerEmail} · {timeAgo(ticket.createdAt)}
            </p>
          </div>

          {/* Conflict banner */}
          {conflictError && (
            <div role="alert" className="ticket-conflict-banner">
              <span>
                ⚠️ <strong>Conflict:</strong> Another agent updated this ticket. Your version is stale.
              </span>
              <button
                onClick={() => {
                  setConflictError(false)
                  refreshTicket()
                  void qc.invalidateQueries({ queryKey: ['ticket-messages', id] })
                }}
                className="ticket-conflict-reload"
              >
                Reload ticket
              </button>
            </div>
          )}

          {/* Action bar */}
          <div className="ticket-toolbar">
            {canStart && (
              <Button
                id="btn-start"
                size="sm"
                variant="secondary"
                loading={startWork.isPending}
                onClick={() => startWork.mutate()}
              >
                Start Work
              </Button>
            )}
            {isAdmin && canReply && (
              <Button
                id="btn-assign"
                size="sm"
                variant="secondary"
                onClick={() => {
                  setVersion(ticket.version)
                  setAssignOpen(true)
                }}
              >
                Assign
              </Button>
            )}
            {canEscalate && isAdmin && (
              <Button
                id="btn-escalate"
                size="sm"
                variant="danger"
                onClick={() => {
                  setVersion(ticket.version)
                  setEscalateOpen(true)
                }}
              >
                Escalate
              </Button>
            )}
            {canResolve && (
              <Button
                id="btn-resolve"
                size="sm"
                variant="outline"
                onClick={() => {
                  setVersion(ticket.version)
                  setResolveOpen(true)
                }}
              >
                ✓ Resolve
              </Button>
            )}
            {canReopen && (
              <Button
                id="btn-reopen"
                size="sm"
                variant="ghost"
                onClick={() => {
                  setVersion(ticket.version)
                  setReopenOpen(true)
                }}
              >
                ↩ Reopen
              </Button>
            )}
            <Button size="sm" variant="ghost" onClick={() => setActivity(!activity)}>
              {activity ? 'Conversation' : 'Activity'}
            </Button>
          </div>
          {activity && (
            <div className="ticket-conversation">
              {events.isLoading && <p>Loading history…</p>}
              {events.isError && <p role="alert">History unavailable.</p>}
              {events.data?.data.map((e) => {
                const detail = JSON.parse(e.payloadJson)
                return (
                  <article className="surface" key={e.id}>
                    <strong>{e.eventType.replace(/([a-z])([A-Z])/g, '$1 $2')}</strong>
                    <p className="hint">{formatDateTime(e.createdAt)}</p>
                    <p>{[detail.from, detail.to].filter(Boolean).join(' → ')}</p>
                    <p>{detail.notes || detail.reason}</p>
                  </article>
                )
              })}
            </div>
          )}
          {!activity && (
            <>
              {/* Conversation */}
              <div className="ticket-conversation">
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
                    senderName={
                      msg.senderType === 'Agent'
                        ? user?.id === msg.senderUserId
                          ? user.fullName
                          : 'Support team'
                        : ticket.customerName
                    }
                    body={msg.body}
                    timestamp={msg.createdAt}
                  />
                ))}
                <AttachmentsPanel
                  ticketId={ticket.id}
                  files={attachmentsQuery.data?.data ?? []}
                  loading={attachmentsQuery.isLoading}
                  onUploaded={() => {
                    void qc.invalidateQueries({ queryKey: ['ticket-attachments', id] })
                  }}
                />
              </div>
            </>
          )}
          {/* Reply composer */}
          {canReply && (
            <div className="ticket-reply-composer">
              <div className="ticket-message-mode-toggle">
                {[
                  { v: 'AgentReply' as MessageType, label: 'Reply to Customer' },
                  { v: 'InternalNote' as MessageType, label: 'Internal Note' },
                ].map(({ v, label }) => (
                  <button
                    key={v}
                    disabled={addMessage.isPending}
                    onClick={() => setMsgType(v)}
                    aria-pressed={msgType === v}
                    className={`ticket-message-mode-button message-mode${msgType === v ? ' active' : ''}`}
                  >
                    {label}
                  </button>
                ))}
              </div>

              {msgError && <p className="ticket-message-error">{msgError}</p>}

              <TextArea
                id="reply-body"
                maxLength={10000}
                disabled={addMessage.isPending}
                aria-label="Message body"
                value={replyBody}
                onChange={(e) => {
                  setReplyBody(e.target.value)
                  setTyping(Boolean(e.target.value.trim()))
                }}
                placeholder={
                  msgType === 'AgentReply'
                    ? 'Type your reply to the customer…'
                    : 'Add an internal note (not visible to customer)…'
                }
                rows={3}
              />
              {typingAgent && (
                <p className="ticket-typing-indicator" aria-live="polite">
                  {typingAgent} is typing…
                </p>
              )}
              <div className="ticket-reply-actions">
                {msgType === 'AgentReply' && (
                  <select
                    disabled={addMessage.isPending}
                    className="field-control"
                    aria-label="Reply template"
                    value=""
                    onChange={(e) => setReplyBody([replyBody, e.target.value].filter(Boolean).join('\n'))}
                  >
                    <option value="">Insert template</option>
                    <option
                      value={
                        'Hi ' +
                        ticket.customerName +
                        ', thanks for reaching out. I’m looking into this and will follow up shortly.'
                      }
                    >
                      Acknowledge
                    </option>
                    <option value="Could you share the steps that led to the issue and any error message you saw?">
                      Request details
                    </option>
                    <option value="We’ve made a change. Could you try again and let us know if that fixed it?">
                      Check resolution
                    </option>
                  </select>
                )}
                {replyBody && <small className="hint">Draft saved</small>}
                <Button
                  id="send-reply"
                  loading={addMessage.isPending}
                  disabled={!replyBody.trim()}
                  onClick={() => addMessage.mutate({ body: replyBody, messageType: msgType })}
                >
                  {msgType === 'AgentReply' ? 'Send Reply' : 'Add Note'}
                </Button>
              </div>
            </div>
          )}
        </div>

        {/* Right sidebar — details + AI */}
        <TicketSidebar
          ticket={ticket}
          insert={
            canReply && msgType === 'AgentReply' && !addMessage.isPending
              ? (run, body) => {
                  setReplyBody([replyBody, body].filter(Boolean).join('\n'))
                  setSource({ run, body })
                  document.getElementById('reply-body')?.focus()
                }
              : undefined
          }
        />
      </div>

      {/* Modals */}
      <ResolveModal
        version={version}
        open={resolveOpen}
        onClose={() => setResolveOpen(false)}
        ticketId={id!}
        onSuccess={() => {
          setResolveOpen(false)
          setConflictError(false)
          refreshTicket()
        }}
        onConflict={() => {
          setResolveOpen(false)
          setConflictError(true)
        }}
      />

      <EscalateModal
        version={version}
        open={escalateOpen}
        onClose={() => setEscalateOpen(false)}
        ticketId={id!}
        onSuccess={() => {
          setEscalateOpen(false)
          setConflictError(false)
          refreshTicket()
        }}
        onConflict={() => {
          setEscalateOpen(false)
          setConflictError(true)
        }}
      />

      <ReopenModal
        version={version}
        open={reopenOpen}
        onClose={() => setReopenOpen(false)}
        ticketId={id!}
        onSuccess={() => {
          setReopenOpen(false)
          setConflictError(false)
          refreshTicket()
        }}
        onConflict={() => {
          setReopenOpen(false)
          setConflictError(true)
        }}
      />

      <AssignModal
        version={version}
        open={assignOpen}
        onClose={() => setAssignOpen(false)}
        ticketId={id!}
        onSuccess={() => {
          setAssignOpen(false)
          setConflictError(false)
          refreshTicket()
        }}
        onConflict={() => {
          setAssignOpen(false)
          setConflictError(true)
        }}
      />
    </AppLayout>
  )
}

function AttachmentsPanel({
  ticketId,
  files,
  loading,
  onUploaded,
}: {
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
    try {
      await attachmentsApi.upload(ticketId, file)
      onUploaded()
    } catch (err) {
      setError(getApiError(err))
    } finally {
      setUploading(false)
    }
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
    } catch (err) {
      setError(getApiError(err))
    }
  }
  return (
    <section aria-labelledby="attachments-heading" className="ticket-attachments">
      <div className="ticket-attachments-header">
        <h2 id="attachments-heading">Attachments</h2>
        <label className="attachment-upload">
          {uploading ? 'Uploading…' : 'Add file'}
          <input
            type="file"
            aria-label="Upload attachment"
            accept=".pdf,.png,.jpg,.jpeg,.txt"
            disabled={uploading}
            onChange={(event) => {
              void upload(event.currentTarget.files?.[0])
              event.currentTarget.value = ''
            }}
          />
        </label>
      </div>
      {error && (
        <p role="alert" className="attachment-error">
          {error}
        </p>
      )}
      {loading && <p className="attachment-muted">Loading attachments…</p>}
      {!loading && files.length === 0 && <p className="attachment-muted">No files attached yet.</p>}
      {files.length > 0 && (
        <ul className="attachment-list">
          {files.map((file) => (
            <li key={file.id}>
              <span>
                {file.fileName} <small>{Math.max(1, Math.ceil(file.sizeBytes / 1024))} KB</small>
              </span>
              <button
                type="button"
                onClick={() => {
                  void download(file.id, file.fileName)
                }}
              >
                Download
              </button>
            </li>
          ))}
        </ul>
      )}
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
    <div className={`ticket-message-row message-row${isAgent ? ' agent' : ''}`}>
      <div className="ticket-message-meta">
        <Avatar name={senderName} size={26} />
        <span className="ticket-message-sender">{senderName}</span>
        {isFirst && <span className="ticket-message-origin">Original request</span>}
        {isInternal && <span className="internal-note-badge">🔒 Internal</span>}
        <span className="ticket-message-time">{formatDateTime(timestamp)}</span>
      </div>
      <div
        className={`ticket-message-content message-content${isInternal ? ' internal' : isAgent ? ' agent' : ' customer'}`}
      >
        {body}
      </div>
    </div>
  )
}

// ── Right sidebar ─────────────────────────────────────────────────────────────

function TicketSidebar({
  ticket,
  insert,
}: {
  ticket: TicketDto
  insert?: (run: string, body: string) => void
}) {
  const timezone = useOrgStore((state) => state.timezone)
  return (
    <div className="ticket-sidebar">
      {/* Details */}
      <Section title="Details">
        <DetailRow label="Customer" value={ticket.customerName} />
        <DetailRow label="Email" value={ticket.customerEmail} />
        <DetailRow label="Assigned Agent" value={ticket.assignedAgentName ?? '—'} />
        <DetailRow label="Assigned Team" value={ticket.assignedTeamName ?? '—'} />
        <DetailRow label="Created" value={formatDateTimeInZone(ticket.createdAt, timezone)} />
        {ticket.resolvedAt && (
          <DetailRow label="Resolved" value={formatDateTimeInZone(ticket.resolvedAt, timezone)} />
        )}
      </Section>

      {/* SLA */}
      {(ticket.firstResponseDeadline || ticket.resolutionDeadline) && (
        <Section title={`SLA (${timezone})`}>
          {ticket.firstResponseDeadline && (
            <SlaRow
              label="First Response"
              deadline={ticket.firstResponseDeadline}
              met={!!ticket.firstRespondedAt}
              timezone={timezone}
            />
          )}
          {ticket.resolutionSlaPausedAt ? (
            <DetailRow label="Resolution" value="Paused" />
          ) : (
            ticket.resolutionDeadline && (
              <SlaRow
                label="Resolution"
                deadline={ticket.resolutionDeadline}
                met={!!ticket.resolvedAt}
                timezone={timezone}
              />
            )
          )}
        </Section>
      )}

      {/* AI Panel */}
      <AiPanel ticketId={ticket.id} insert={insert} />
    </div>
  )
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <div>
      <p className="sidebar-section-title">{title}</p>
      <div className="sidebar-section-content">{children}</div>
    </div>
  )
}

function DetailRow({ label, value }: { label: string; value: string }) {
  return (
    <div className="detail-row">
      <span className="detail-row-label">{label}</span>
      <span className="detail-row-value">{value}</span>
    </div>
  )
}

function SlaRow({
  label,
  deadline,
  met,
  timezone,
}: {
  label: string
  deadline: string
  met: boolean
  timezone: string
}) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 30_000)
    return () => window.clearInterval(timer)
  }, [])
  const dl = new Date(deadline).getTime()
  const breached = !met && now !== 0 && dl < now
  const slaState = met ? 'met' : breached ? 'breached' : 'pending'

  return (
    <div className="detail-row">
      <span className="sla-label">{label}</span>
      <span data-sla-state={slaState} className="sla-state sla-status">
        {met ? '✓ Met' : breached ? '✗ Breached' : formatDateTimeInZone(deadline, timezone)}
      </span>
    </div>
  )
}

// ── Action Modals ─────────────────────────────────────────────────────────────

function ResolveModal({
  version,
  open,
  onClose,
  ticketId,
  onSuccess,
  onConflict,
}: {
  version?: number
  open: boolean
  onClose: () => void
  ticketId: string
  onSuccess: () => void
  onConflict: () => void
}) {
  const [category, setCategory] = useState('')
  const [notes, setNotes] = useState('')
  const [error, setError] = useState('')

  const resolve = useMutation({
    mutationFn: () =>
      ticketsApi.resolve(ticketId, { resolutionCategory: category, resolutionNotes: notes }, version),
    onSuccess,
    onError: (err) => {
      if (isConflict(err)) {
        onConflict()
        return
      }
      setError(getApiError(err))
    },
  })

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Resolve Ticket"
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={!category.trim() || !notes.trim()}
            loading={resolve.isPending}
            onClick={() => resolve.mutate()}
          >
            Resolve
          </Button>
        </>
      }
    >
      <div className="form-stack">
        {error && <p className="form-error">{error}</p>}
        <Input
          id="resolve-category"
          label="Resolution Category"
          value={category}
          onChange={(e) => setCategory(e.target.value)}
          placeholder="e.g. Bug Fixed, User Error, Escalated"
          required
        />
        <TextArea
          id="resolve-notes"
          label="Resolution Notes"
          value={notes}
          onChange={(e) => setNotes(e.target.value)}
          required
          maxLength={2000}
          placeholder="Describe the resolution…"
          rows={4}
        />
      </div>
    </Modal>
  )
}

function EscalateModal({
  version,
  open,
  onClose,
  ticketId,
  onSuccess,
  onConflict,
}: {
  version?: number
  open: boolean
  onClose: () => void
  ticketId: string
  onSuccess: () => void
  onConflict: () => void
}) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState('')

  const escalate = useMutation({
    mutationFn: () => ticketsApi.escalate(ticketId, { reason }, version),
    onSuccess,
    onError: (err) => {
      if (isConflict(err)) {
        onConflict()
        return
      }
      setError(getApiError(err))
    },
  })

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Escalate Ticket"
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="danger" size="sm" loading={escalate.isPending} onClick={() => escalate.mutate()}>
            Escalate
          </Button>
        </>
      }
    >
      <div className="form-stack">
        {error && <p className="form-error">{error}</p>}
        <TextArea
          id="escalate-reason"
          label="Reason for Escalation"
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          placeholder="Describe why this needs escalation…"
          rows={4}
        />
      </div>
    </Modal>
  )
}

function ReopenModal({
  version,
  open,
  onClose,
  ticketId,
  onSuccess,
  onConflict,
}: {
  version?: number
  open: boolean
  onClose: () => void
  ticketId: string
  onSuccess: () => void
  onConflict: () => void
}) {
  const [reason, setReason] = useState('')
  const [error, setError] = useState('')

  const reopen = useMutation({
    mutationFn: () => ticketsApi.reopen(ticketId, { reason }, version),
    onSuccess,
    onError: (err) => {
      if (isConflict(err)) {
        onConflict()
        return
      }
      setError(getApiError(err))
    },
  })

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Reopen Ticket"
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>
            Cancel
          </Button>
          <Button size="sm" loading={reopen.isPending} onClick={() => reopen.mutate()}>
            Reopen
          </Button>
        </>
      }
    >
      <div className="form-stack">
        {error && <p className="form-error">{error}</p>}
        <TextArea
          id="reopen-reason"
          label="Reason for Reopening"
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          placeholder="Why is the customer reopening this ticket?"
          rows={3}
        />
      </div>
    </Modal>
  )
}

function AssignModal({
  version,
  open,
  onClose,
  ticketId,
  onSuccess,
  onConflict,
}: {
  version?: number
  open: boolean
  onClose: () => void
  ticketId: string
  onSuccess: () => void
  onConflict: () => void
}) {
  const [teamId, setTeamId] = useState('')
  const [agentId, setAgentId] = useState('')
  const [error, setError] = useState('')

  const { data: teamsData } = useQuery({ queryKey: ['teams'], queryFn: teamsApi.list, enabled: open })
  const { data: usersData, isLoading: usersLoading } = useQuery({
    queryKey: ['org-users'],
    queryFn: usersApi.list,
    enabled: open,
  })

  const teamOptions = (teamsData?.data?.data ?? []).map((t) => ({ value: t.id, label: t.name }))
  const agentOptions = (usersData?.data?.data ?? [])
    .filter((u) => u.status === 'Active' && u.role === 'SupportAgent')
    .map((u) => ({ value: u.id, label: `${u.fullName} (${u.role})` }))

  const assign = useMutation({
    mutationFn: () =>
      ticketsApi.assign(
        ticketId,
        {
          teamId: teamId || null,
          agentId: agentId || null,
        },
        version,
      ),
    onSuccess,
    onError: (err) => {
      if (isConflict(err)) {
        onConflict()
        return
      }
      setError(getApiError(err))
    },
  })

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Assign Ticket"
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>
            Cancel
          </Button>
          <Button
            size="sm"
            loading={assign.isPending}
            disabled={assign.isPending || usersLoading || (!agentId && !teamId)}
            onClick={() => assign.mutate()}
          >
            Assign
          </Button>
        </>
      }
    >
      <div className="form-stack">
        {error && <p className="form-error">{error}</p>}
        <Select
          label="Assign to Agent"
          value={agentId}
          onChange={setAgentId}
          options={agentOptions}
          placeholder="— No agent —"
        />
        <Select
          label="Assign to Team"
          value={teamId}
          onChange={setTeamId}
          options={teamOptions}
          placeholder="— No team —"
        />
        <p className="field-hint">You can assign an agent, a team, or both.</p>
      </div>
    </Modal>
  )
}
