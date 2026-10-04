import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router-dom'
import { portalApi } from '@/api/portal'
import { useAuthStore } from '@/stores/authStore'
import { authApi } from '@/api/auth'

export function CustomerPortalPage() {
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [subject, setSubject] = useState('')
  const [description, setDescription] = useState('')
  const [reply, setReply] = useState('')
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const tickets = useQuery({ queryKey: ['portal-tickets'], queryFn: portalApi.list })
  const selected = useQuery({ queryKey: ['portal-ticket', selectedId], queryFn: () => portalApi.get(selectedId!), enabled: !!selectedId })
  const create = useMutation({ mutationFn: () => portalApi.create({ subject, description, priority: 'Medium' }), onSuccess: async result => { setSubject(''); setDescription(''); setSelectedId(result.data.id); await queryClient.invalidateQueries({ queryKey: ['portal-tickets'] }) } })
  const sendReply = useMutation({ mutationFn: () => portalApi.reply(selectedId!, reply), onSuccess: async () => { setReply(''); await queryClient.invalidateQueries({ queryKey: ['portal-ticket', selectedId] }) } })
  const user = useAuthStore(state => state.user)

  async function logout() {
    try { await authApi.logout() } finally { useAuthStore.getState().clearAuth(); navigate('/login') }
  }

  return <main className="portal-shell">
    <header className="portal-header"><div><img src="/favicon.svg" alt="" width="30" height="30" /><span>SignalDesk customer portal</span></div><div><span>{user?.fullName}</span><a href="/account/security">Account security</a><button onClick={logout}>Sign out</button></div></header>
    <div className="portal-content"><section className="portal-list"><h1>Your support requests</h1><button className="portal-primary" onClick={() => setSelectedId(null)}>New request</button>
      {tickets.data?.data.map(ticket => <button className={`portal-ticket ${ticket.id === selectedId ? 'selected' : ''}`} key={ticket.id} onClick={() => setSelectedId(ticket.id)}><strong>#{ticket.ticketNumber} {ticket.subject}</strong><span>{ticket.status} · {ticket.priority}</span></button>)}
      {tickets.isLoading && <p>Loading requests…</p>}{tickets.isError && <p role="alert">Could not load your requests. Please try again.</p>}
    </section>
    <section className="portal-detail">
      {selectedId ? <>
        {selected.data?.data && <><h2>#{selected.data.data.ticketNumber} {selected.data.data.subject}</h2><p>{selected.data.data.description}</p><div className="portal-messages">{selected.data.data.messages?.map(message => <article key={message.id}><span>{message.senderType} · {new Date(message.createdAt).toLocaleString()}</span><p>{message.body}</p></article>)}</div>
          {selected.data.data.status !== 'Closed' && <form onSubmit={event => { event.preventDefault(); sendReply.mutate() }}><label htmlFor="portal-reply">Add a reply</label><textarea id="portal-reply" value={reply} onChange={event => setReply(event.target.value)} required maxLength={10000} /><button className="portal-primary" disabled={sendReply.isPending}>Send reply</button>{sendReply.isError && <p role="alert">Could not send your reply.</p>}</form>}</>}
        {selected.isLoading && <p>Loading request…</p>}{selected.isError && <p role="alert">Could not load this request.</p>}
      </> : <><h2>Create a support request</h2><form onSubmit={event => { event.preventDefault(); create.mutate() }}><label htmlFor="portal-subject">Subject</label><input id="portal-subject" value={subject} onChange={event => setSubject(event.target.value)} required maxLength={300} /><label htmlFor="portal-description">How can we help?</label><textarea id="portal-description" value={description} onChange={event => setDescription(event.target.value)} required maxLength={50000} /><button className="portal-primary" disabled={create.isPending}>Submit request</button>{create.isError && <p role="alert">Could not create your request.</p>}</form></>}
    </section></div>
  </main>
}
