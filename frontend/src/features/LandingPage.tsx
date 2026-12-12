import { useState } from 'react'
import { Link } from 'react-router-dom'
import {
  ArrowLeft, ArrowRight, ChevronDown, CirclePlay, Clock3, Inbox, MessagesSquare,
  PanelsTopLeft, Sparkles, UserRound, UserRoundMinus,
} from 'lucide-react'
import './landing.css'

const tickets = [
  { subject: 'Unable to sign in after password reset', name: 'Maya Patel', status: 'Open', priority: 'Urgent', time: '2m', owner: '', risk: true,
    message: 'I followed the link in my email, but the new password still doesn’t work. Could you help me get back into my account?' },
  { subject: 'Update billing address on invoice', name: 'James Chen', status: 'In progress', priority: 'High', time: '8m', owner: 'You', risk: false,
    message: 'We just moved offices. Can I change the billing address on our latest invoice before sending it to finance?' },
  { subject: 'Invite a new team member', name: 'Sofia Reyes', status: 'Waiting', priority: 'Medium', time: '16m', owner: 'Alex', risk: false,
    message: 'Our new teammate hasn’t received her invitation. How can I send it again?' },
  { subject: 'Export monthly reports', name: 'Noah Wilson', status: 'Resolved', priority: 'Low', time: '32m', owner: 'You', risk: false,
    message: 'Thanks for walking me through the export options. I have the report I needed.' },
]

const views = [
  { label: 'All tickets', icon: Inbox, items: tickets },
  { label: 'My tickets', icon: UserRound, items: tickets.filter(t => t.owner === 'You') },
  { label: 'Unassigned', icon: UserRoundMinus, items: tickets.filter(t => !t.owner) },
  { label: 'SLA at risk', icon: Clock3, items: tickets.filter(t => t.risk) },
]

function QueuePreview() {
  const [view, setView] = useState(views[0])
  const [ticket, setTicket] = useState<typeof tickets[number]>()
  return (
    <section className="sample" id="preview" aria-label="Interactive ticket queue preview">
      <div className="sample-side">
        <div className="wordmark"><img src="/favicon.svg" width="27" height="27" alt="" />SignalDesk</div>
        <div className="sample-views">
          {views.map(v => (
            <button key={v.label} aria-pressed={view === v} onClick={() => { setView(v); setTicket(undefined) }}>
              <v.icon size={17} />{v.label}<span>{v.items.length}</span>
            </button>
          ))}
        </div>
      </div>
      <div className="sample-main">
        <div className="sample-title">
          <h2>{ticket ? 'Ticket details' : view === views[0] ? 'Ticket queue' : view.label}</h2>
          <span><PanelsTopLeft size={15} /> Interactive preview</span>
        </div>
        {ticket ? (
          <div className="sample-message">
            <button onClick={() => setTicket(undefined)}><ArrowLeft size={16} /> Back to queue</button>
            <h3>{ticket.subject}</h3>
            <p>{ticket.name} · {ticket.time} ago</p>
            <p>{ticket.message}</p>
            <strong>{ticket.owner ? 'Assigned to ' + ticket.owner : 'Unassigned'}</strong>
          </div>
        ) : (
          <>
            <div className="sample-row sample-labels" aria-hidden="true">
              <span>Ticket</span><span>Status</span><span>Priority</span><span>Updated</span>
            </div>
            {view.items.map(t => (
              <button className="sample-row" key={t.subject} onClick={() => setTicket(t)}>
                <span className="sample-person">
                  <span aria-hidden="true">{t.name.split(' ').map(n => n[0]).join('')}</span>
                  <span><strong>{t.subject}</strong>{t.name}</span>
                </span>
                <span className="sample-status" data-status={t.status}>{t.status}</span>
                <span className="sample-priority" data-priority={t.priority}>{t.priority}</span>
                <span>{t.time} ago</span>
              </button>
            ))}
          </>
        )}
      </div>
    </section>
  )
}

const features = [
  { icon: Inbox, title: 'Find what needs attention', copy: 'See unassigned tickets and approaching deadlines. Assign work to a teammate or pick it up yourself.' },
  { icon: Sparkles, title: 'Write a better reply', copy: 'Compare an AI draft with the articles it cites. Edit the wording, ask a teammate in a private note, then send.' },
  { icon: MessagesSquare, title: 'Keep customers in the loop', copy: 'Customers can follow the conversation by email, upload files in the portal and rate the help they receive.' },
]
const questions = [
  ['How do I start a workspace?', 'Choose Sign up and enter your organization and account details. Save the organization slug you create. Your team will use it to sign in.'],
  ['Can customers see internal notes?', 'No. Customers see public replies on their own requests. Internal notes stay with your support team.'],
  ['Does AI send replies automatically?', 'No. When AI is configured, agents can review suggested replies, check the sources and edit the text before sending.'],
  ['How do I check an existing request?', 'Follow the link in your support email. Sign in with the organization slug and customer account you used for that request.'],
]

export function LandingPage() {
  return (
    <div className="landing">
      <header className="landing-bar">
        <Link className="wordmark" to="/"><img src="/favicon.svg" width="34" height="34" alt="" />SignalDesk</Link>
        <nav aria-label="Explore SignalDesk">
          <a href="#preview">Product</a>
          <a href="#features">How it works</a>
          <a href="#faq">FAQ</a>
        </nav>
        <div>
          <Link to="/login">Sign in</Link>
          <Link to="/register" className="landing-cta">Sign up <ArrowRight size={16} /></Link>
        </div>
      </header>
      <main>
        <div className="landing-intro">
          <h1>Customer support,<br /><em>without the noise.</em></h1>
          <p>Bring tickets, team conversations and AI-assisted replies together in one shared workspace.</p>
          <div>
            <Link to="/register" className="landing-cta">Get started <ArrowRight size={18} /></Link>
            <a href="#preview" className="landing-cta landing-secondary"><CirclePlay size={19} /> Try the demo</a>
          </div>
        </div>
        <QueuePreview />
        <section className="landing-features" id="features">
          <h2>From first message to resolution.</h2>
          <div>
            {features.map(f => (
              <div key={f.title}>
                <f.icon size={26} />
                <h3>{f.title}</h3>
                <p>{f.copy}</p>
              </div>
            ))}
          </div>
        </section>
        <section className="landing-faq" id="faq">
          <h2>Frequently asked questions</h2>
          {questions.map(([question, answer]) => (
            <details key={question}>
              <summary>{question}<ChevronDown size={18} /></summary>
              <p>{answer}</p>
            </details>
          ))}
        </section>
      </main>
      <footer>
        <span className="wordmark"><img src="/favicon.svg" width="28" height="28" alt="" />SignalDesk</span>
        <Link to="/register">Create your workspace <ArrowRight size={16} /></Link>
      </footer>
    </div>
  )
}
