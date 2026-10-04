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

  const [slug, setSlug]       = useState('')
  const [email, setEmail]     = useState('')
  const [password, setPassword] = useState('')
  const [mfaCode, setMfaCode] = useState('')
  const [error, setError]     = useState('')
  const [loading, setLoading] = useState(false)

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
      <form onSubmit={handleSubmit} className="sd-style-ae1f6892">
        <div className="sd-style-b1910ee7">
          <img src="/favicon.svg" alt="" width="38" height="38" />
          <h1 className="sd-style-9d77eaec">Sign in to SignalDesk</h1>
          <p className="sd-style-41884ea6">
            Customer support operations platform
          </p>
        </div>

        {error && (
          <div className="sd-style-2b86b4e2">
            {error}
          </div>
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
        <Input id="login-mfa" label="Authenticator code (if enabled)" inputMode="numeric" autoComplete="one-time-code" value={mfaCode} onChange={event => setMfaCode(event.target.value)} maxLength={6} />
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

        <Button id="login-submit" type="submit" loading={loading} size="lg" className="sd-style-8b804706">
          Sign In
        </Button>

        <p className="sd-style-996aad97">
          New to SignalDesk?{' '}
          <Link to="/register" className="sd-style-64ac89c9">Register your organization</Link>
        </p>
        <p><Link to="/forgot-password">Forgot your password?</Link></p>
      </form>
    </AuthShell>
  )
}

function AuthShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="sd-style-b67d34fe">
      {/* Background glow blobs */}
      <div  className="sd-style-46ba60fb"/>
      <div  className="sd-style-ed205827"/>

      <div className="sd-style-a8b38dbd">
        {children}
      </div>
    </div>
  )
}

export { AuthShell }
