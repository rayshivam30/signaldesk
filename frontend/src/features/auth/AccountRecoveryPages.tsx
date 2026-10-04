import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { AuthShell } from './LoginPage'

export function ForgotPasswordPage() {
  const [organizationSlug, setOrganizationSlug] = useState('')
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [error, setError] = useState('')
  async function submit(event: React.FormEvent) {
    event.preventDefault(); setError('')
    try { await authApi.forgotPassword(organizationSlug, email); setSent(true) }
    catch { setError('We could not process that request. Please try again shortly.') }
  }
  return <AuthShell><h1>Reset your password</h1>{sent ? <p>If the account exists, a password reset email has been sent.</p> : <form onSubmit={submit}>
    <label htmlFor="recovery-org">Organization slug</label><input id="recovery-org" value={organizationSlug} onChange={event => setOrganizationSlug(event.target.value)} required />
    <label htmlFor="recovery-email">Email</label><input id="recovery-email" type="email" value={email} onChange={event => setEmail(event.target.value)} required />
    {error && <p role="alert">{error}</p>}<button className="portal-primary">Send reset link</button>
  </form>}<p><Link to="/login">Return to sign in</Link></p></AuthShell>
}

export function SetPasswordPage() {
  const [params] = useSearchParams()
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState('')
  const [done, setDone] = useState(false)
  const token = params.get('token') ?? ''
  async function submit(event: React.FormEvent) {
    event.preventDefault(); setError('')
    if (password !== confirm) { setError('Passwords do not match.'); return }
    try { await authApi.setPassword(token, password); setDone(true) }
    catch (failure) { setError((failure as { response?: { data?: { detail?: string } } })?.response?.data?.detail ?? 'This link is invalid or expired.') }
  }
  return <AuthShell><h1>Choose a password</h1>{done ? <><p>Your password is set. You can now sign in.</p><Link to="/login">Sign in</Link></> : <form onSubmit={submit}>
    <label htmlFor="new-password">New password</label><input id="new-password" type="password" autoComplete="new-password" minLength={12} maxLength={128} value={password} onChange={event => setPassword(event.target.value)} required />
    <label htmlFor="confirm-password">Confirm password</label><input id="confirm-password" type="password" autoComplete="new-password" minLength={12} maxLength={128} value={confirm} onChange={event => setConfirm(event.target.value)} required />
    {error && <p role="alert">{error}</p>}<button className="portal-primary" disabled={!token}>Set password</button>
  </form>}</AuthShell>
}
