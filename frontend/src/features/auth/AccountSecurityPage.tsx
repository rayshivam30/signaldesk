import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { authApi } from '@/api/auth'
import { Link } from 'react-router-dom'
import { useAuthStore } from '@/stores/authStore'

export function AccountSecurityPage() {
  const [secret, setSecret] = useState('')
  const [code, setCode] = useState('')
  const [message, setMessage] = useState('')
  const queryClient = useQueryClient()
  const status = useQuery({ queryKey: ['mfa-status'], queryFn: () => authApi.mfaStatus() })
  const setup = useMutation({ mutationFn: authApi.setupMfa, onSuccess: result => { setSecret(result.data.secret); setMessage('Add this secret to an authenticator app, then enter its current six-digit code.') } })
  const confirm = useMutation({ mutationFn: () => authApi.confirmMfa(code), onSuccess: async () => { setSecret(''); setCode(''); setMessage('Multi-factor authentication is enabled.'); await queryClient.invalidateQueries({ queryKey: ['mfa-status'] }) } })
  const disable = useMutation({ mutationFn: () => authApi.disableMfa(code), onSuccess: async () => { setCode(''); setMessage('Multi-factor authentication is disabled.'); await queryClient.invalidateQueries({ queryKey: ['mfa-status'] }) } })
  const failed = setup.isError || confirm.isError || disable.isError
  const isCustomer = useAuthStore(state => state.user?.role === 'Customer')

  const content = <><PageHeader title="Account security" subtitle="Protect your SignalDesk account with an authenticator app." />
    <section className="portal-detail"><h2>Authenticator app</h2>{status.isLoading ? <p>Checking status…</p> : <p>Status: <strong>{status.data?.data.enabled ? 'Enabled' : 'Not enabled'}</strong></p>}
      {message && <p role="status">{message}</p>}{failed && <p role="alert">The request failed. Verify your code and try again.</p>}
      {!status.data?.data.enabled && !secret && <button className="portal-primary" onClick={() => setup.mutate()} disabled={setup.isPending}>Set up authenticator</button>}
      {secret && <div><label htmlFor="mfa-secret">Setup key</label><input id="mfa-secret" readOnly value={secret} /><p>Enter this key in any TOTP authenticator. Keep it private.</p></div>}
      {!status.data?.data.enabled && secret && <form onSubmit={event => { event.preventDefault(); confirm.mutate() }}><label htmlFor="mfa-code">Current six-digit code</label><input id="mfa-code" inputMode="numeric" autoComplete="one-time-code" value={code} onChange={event => setCode(event.target.value)} minLength={6} maxLength={6} required /><button className="portal-primary" disabled={confirm.isPending}>Confirm setup</button></form>}
      {status.data?.data.enabled && <form onSubmit={event => { event.preventDefault(); disable.mutate() }}><label htmlFor="mfa-disable-code">Current six-digit code to disable MFA</label><input id="mfa-disable-code" inputMode="numeric" autoComplete="one-time-code" value={code} onChange={event => setCode(event.target.value)} minLength={6} maxLength={6} required /><button className="portal-primary" disabled={disable.isPending}>Disable MFA</button></form>}
    </section></>
  if (isCustomer) return <main className="portal-shell"><header className="portal-header"><Link to="/portal">← Customer portal</Link><span>Account security</span></header><div className="portal-content account-security-content">{content}</div></main>
  return <AppLayout><div className="page-container">{content}</div></AppLayout>
}
