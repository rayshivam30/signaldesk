import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { Paperclip, Plus, Star } from 'lucide-react'
import { portalApi } from '@/api/portal'
import { useAuthStore } from '@/stores/authStore'
import { authApi } from '@/api/auth'
import { useDraft } from '@/hooks/useDraft'
import { getApiError, timeAgo } from '@/utils/format'
import { Input, Select, TextArea } from '@/components/ui/Input'
import { Button } from '@/components/ui/Button'

export function CustomerPortalPage() {
  const [params, setParams] = useSearchParams()
  const id = params.get('ticket')
  const [page, setPage] = useState(1)
  const user = useAuthStore((state) => state.user)
  const navigate = useNavigate()
  const tickets = useQuery({
    queryKey: ['portal-tickets', page],
    queryFn: () => portalApi.list(page),
    refetchInterval: 30000,
  })
  async function logout() {
    try {
      await authApi.logout()
    } finally {
      useAuthStore.getState().clearAuth()
      navigate('/login')
    }
  }
  return (
    <main className="portal-shell">
      <header className="portal-header">
        <div className="wordmark">
          <img src="/favicon.svg" width="32" alt="" />
          SignalDesk
        </div>
        <div>
          <span>{user?.fullName}</span>
          <Link to="/account/security">Account security</Link>
          <button onClick={logout}>Sign out</button>
        </div>
      </header>
      <div className="portal-content">
        <section className="portal-list">
          <h1>Your support requests</h1>
          <Button onClick={() => setParams({})}>
            <Plus size={16} />
            New request
          </Button>
          {tickets.isLoading && <p>Loading requests…</p>}
          {tickets.isError && (
            <p role="alert">
              Could not load requests. <button onClick={() => void tickets.refetch()}>Retry</button>
            </p>
          )}
          {tickets.data?.data.map((t) => (
            <button
              key={t.id}
              className={'portal-ticket' + (id === t.id ? ' selected' : '')}
              onClick={() => setParams({ ticket: t.id })}
            >
              <strong>
                #{t.ticketNumber} {t.subject}
              </strong>
              <span>
                {t.status.replace(/([a-z])([A-Z])/g, '$1 $2')} · {t.priority}
              </span>
            </button>
          ))}
          {(page > 1 || tickets.data?.headers['x-has-more'] === 'True') && (
            <div className="queue-foot">
              <Button variant="secondary" disabled={page === 1} onClick={() => setPage(page - 1)}>
                Previous
              </Button>
              <Button
                variant="secondary"
                disabled={tickets.data?.headers['x-has-more'] !== 'True'}
                onClick={() => setPage(page + 1)}
              >
                Next
              </Button>
            </div>
          )}
        </section>
        <section className="portal-detail">
          {id ? (
            <Request key={id} id={id} />
          ) : (
            <NewRequest
              open={(ticket) => {
                setPage(1)
                setParams({ ticket })
              }}
            />
          )}
        </section>
      </div>
    </main>
  )
}

function NewRequest({ open }: { open: (id: string) => void }) {
  const qc = useQueryClient()
  const [subject, setSubject] = useState('')
  const [priority, setPriority] = useState('Medium')
  const draft = useDraft('portal:new')
  const [key, setKey] = useState(() => crypto.randomUUID())
  const create = useMutation({
    mutationFn: () => portalApi.create({ subject, description: draft.body, priority }, key),
    onSuccess: (result) => {
      draft.setBody('')
      void qc.invalidateQueries({ queryKey: ['portal-tickets'] })
      open(result.data.id)
    },
  })
  return (
    <>
      <h2>Create a support request</h2>
      <form
        onChange={() => setKey(crypto.randomUUID())}
        onSubmit={(e) => {
          e.preventDefault()
          create.mutate()
        }}
      >
        <Input
          id="portal-subject"
          label="Subject"
          value={subject}
          onChange={(e) => setSubject(e.target.value)}
          maxLength={300}
          required
        />
        <Select
          label="Priority"
          value={priority}
          onChange={setPriority}
          options={['Low', 'Medium', 'High', 'Urgent'].map((value) => ({ value, label: value }))}
        />
        <TextArea
          id="portal-description"
          label="How can we help?"
          value={draft.body}
          onChange={(e) => draft.setBody(e.target.value)}
          maxLength={50000}
          required
        />
        <p className="hint">You can attach files after submitting the request.</p>
        <Button loading={create.isPending}>Submit request</Button>
        {create.isError && <p role="alert">{getApiError(create.error)}</p>}
      </form>
    </>
  )
}

function Request({ id }: { id: string }) {
  const qc = useQueryClient()
  const draft = useDraft('portal:' + id)
  const query = useQuery({
    queryKey: ['portal-ticket', id],
    queryFn: () => portalApi.get(id),
    refetchInterval: 15000,
  })
  const ticket = query.data?.data
  const refresh = () => {
    void query.refetch()
    void qc.invalidateQueries({ queryKey: ['portal-tickets'] })
  }
  const reply = useMutation({
    mutationFn: () => portalApi.reply(id, draft.body, draft.key),
    onSuccess: () => {
      draft.setBody('')
      refresh()
    },
  })
  const rating = useMutation({ mutationFn: (n: number) => portalApi.rate(id, n), onSuccess: refresh })
  const upload = useMutation({ mutationFn: (file: File) => portalApi.upload(id, file) })
  if (query.isError)
    return (
      <p role="alert">
        Request unavailable. <Link to="/portal">Return to requests</Link>
      </p>
    )
  if (!ticket) return <p>Loading request…</p>
  return (
    <>
      <Link to="/portal">← All requests</Link>
      <h2>
        #{ticket.ticketNumber} {ticket.subject}
      </h2>
      <p>{ticket.description}</p>
      <div className="portal-messages">
        {ticket.messages?.map((m) => (
          <article key={m.id}>
            <span>
              {m.senderType === 'Customer' ? 'You' : 'Support'} · {timeAgo(m.createdAt)}
            </span>
            <p>{m.body}</p>
          </article>
        ))}
      </div>
      {['Resolved', 'Closed'].includes(ticket.status) && (
        <div className="surface">
          {ticket.rating ? (
            <p>Thank you for rating support {ticket.rating}/5.</p>
          ) : (
            <>
              <strong>How was your support experience?</strong>
              <div className="inline-tools">
                {[1, 2, 3, 4, 5].map((n) => (
                  <Button
                    key={n}
                    variant="secondary"
                    size="sm"
                    disabled={rating.isPending}
                    onClick={() => rating.mutate(n)}
                  >
                    {n}
                    <Star size={13} />
                  </Button>
                ))}
              </div>
            </>
          )}
          {rating.isError && <p role="alert">{getApiError(rating.error)}</p>}
        </div>
      )}
      {ticket.status !== 'Closed' && (
        <>
          <form
            onSubmit={(event) => {
              event.preventDefault()
              reply.mutate()
            }}
          >
            <TextArea
              id="portal-reply"
              label="Add a reply"
              value={draft.body}
              onChange={(e) => draft.setBody(e.target.value)}
              required
              maxLength={10000}
              disabled={reply.isPending}
            />
            <Button loading={reply.isPending}>
              {ticket.status === 'Resolved' ? 'Reopen and send reply' : 'Send reply'}
            </Button>
            {reply.isError && <p role="alert">{getApiError(reply.error)}</p>}
          </form>
          <div className="stack upload">
            <label htmlFor="file">
              <Paperclip size={15} /> Attach a file · up to 10 MB
            </label>
            <input
              id="file"
              type="file"
              disabled={upload.isPending}
              accept=".jpg,.jpeg,.pdf,.png,.txt"
              onChange={(e) => {
                const file = e.target.files?.[0]
                if (file) upload.mutate(file)
              }}
            />
            {upload.isSuccess && <p role="status">File shared with support.</p>}
            {upload.isError && <p role="alert">{getApiError(upload.error)}</p>}
          </div>
        </>
      )}
    </>
  )
}
