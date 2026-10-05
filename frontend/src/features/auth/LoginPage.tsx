import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { useAuthStore } from '@/stores/authStore'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { getApiError } from '@/utils/format'

export function LoginPage() {
  const navigate = useNavigate()
  const { setAuth } = useAuthStore()

  const [slug, setSlug]         = useState('')
  const [email, setEmail]       = useState('')
  const [password, setPassword] = useState('')
  const [mfaCode, setMfaCode]   = useState('')
  const [error, setError]       = useState('')
  const [loading, setLoading]   = useState(false)

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    setError('')
    setLoading(true)
    try {
      const res = await authApi.login({ organizationSlug: slug, email, password, mfaCode: mfaCode || undefined })
      const { expiresAt, user } = res.data
      setAuth(user, expiresAt)
      navigate(user.role === 'Customer' ? '/portal' : '/tickets')
    } catch (err) {
      setError(getApiError(err))
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthShell>
      <form onSubmit={handleSubmit} className="auth-form">
        <div className="auth-logo">
          <img src="/favicon.svg" alt="" width="38" height="38" />
          <h1 className="auth-title gradient-text">Sign in to SignalDesk</h1>
          <p className="auth-subtitle">Customer support operations platform</p>
        </div>

        {error && (
          <div role="alert" className="auth-error">{error}</div>
        )}

        <Input
          id="login-org-slug"
          label="Organization Slug"
          type="text"
          value={slug}
          onChange={(e) => setSlug(e.target.value)}
          placeholder="my-company"
          autoComplete="organization"
          required
        />
        <Input
          id="login-mfa"
          label="Authenticator code (if enabled)"
          inputMode="numeric"
          autoComplete="one-time-code"
          value={mfaCode}
          onChange={event => setMfaCode(event.target.value)}
          maxLength={6}
        />
        <Input
          id="login-email"
          label="Email"
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder="you@company.com"
          autoComplete="email"
          required
        />
        <Input
          id="login-password"
          label="Password"
          type="password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          placeholder="••••••••••••"
          autoComplete="current-password"
          required
        />

        <Button id="login-submit" type="submit" loading={loading} size="lg" className="w-full">
          Sign In
        </Button>

        <p className="auth-footer-text">
          New to SignalDesk?{' '}
          <Link to="/register" className="auth-link">Register your organization</Link>
        </p>
        <p className="auth-footer-text">
          <Link to="/forgot-password">Forgot your password?</Link>
        </p>
      </form>
    </AuthShell>
  )
}

function AuthShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="auth-shell">
      <div className="auth-bg-blob auth-bg-blob-left" aria-hidden="true" />
      <div className="auth-bg-blob auth-bg-blob-right" aria-hidden="true" />
      <div className="auth-card">{children}</div>
    </div>
  )
}

export { AuthShell }
