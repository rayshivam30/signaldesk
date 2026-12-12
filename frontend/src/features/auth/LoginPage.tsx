import { useState } from 'react'
import { isAxiosError } from 'axios'
import { Eye, EyeOff } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { useAuthStore } from '@/stores/authStore'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { getApiError } from '@/utils/format'

const localDemo = import.meta.env.DEV && ['127.0.0.1', 'localhost', '[::1]'].includes(window.location.hostname)

export function LoginPage() {
  const navigate = useNavigate()
  const { setAuth } = useAuthStore()

  const [slug, setSlug] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [mfaCode, setMfaCode] = useState('')
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  function fillDemo() {
    setSlug('acme-support')
    setEmail('admin@acme-support.demo')
    setPassword('Demo@SignalDesk1!')
    setShowPassword(false)
    setMfaCode('')
    setError('')
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    setError('')
    setLoading(true)
    try {
      const res = await authApi.login({
        organizationSlug: slug,
        email,
        password,
        mfaCode: mfaCode || undefined,
      })
      const { expiresAt, user } = res.data
      setAuth(user, expiresAt)
      navigate(user.role === 'Customer' ? '/portal' + window.location.search : '/tickets')
    } catch (err) {
      if (isAxiosError(err) && err.response?.status === 401) {
        setError(password !== password.trim()
          ? 'Sign-in failed. Your password starts or ends with a space. Check that it was intentional.'
          : 'Sign-in failed. Check your organization slug, email, password and any authenticator code.')
      } else {
        setError(getApiError(err))
      }
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthShell>
      <form onSubmit={handleSubmit} className="auth-form">
        <div className="auth-logo">
          <h1 className="auth-title gradient-text">Sign in to SignalDesk</h1>
          <p className="auth-subtitle">Enter your workspace details to continue.</p>
        </div>

        {error && (
          <div role="alert" className="auth-error">
            {error}
          </div>
        )}

        <div className="auth-organization">
          {localDemo && (
            <button type="button" className="fill-demo" onClick={fillDemo} disabled={loading}>
              Fill demo account
            </button>
          )}
          <Input
            id="login-org-slug"
            label="Organization Slug"
            type="text"
            value={slug}
            onChange={(e) => setSlug(e.target.value)}
            placeholder="my-company"
            autoComplete="organization"
            autoCapitalize="none"
            spellCheck={false}
            required
          />
        </div>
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
        <div className="auth-password">
          <Link to="/forgot-password">Forgot password?</Link>
          <Input
            id="login-password"
            label="Password"
            type={showPassword ? 'text' : 'password'}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="••••••••••••"
            autoComplete="current-password"
            autoCapitalize="none"
            spellCheck={false}
            required
          />
          <button
            type="button"
            className="password-visibility"
            aria-label={showPassword ? 'Hide password' : 'Show password'}
            onClick={() => setShowPassword(!showPassword)}
          >
            {showPassword ? <EyeOff size={18} /> : <Eye size={18} />}
          </button>
        </div>

        <details className="mfa-toggle">
          <summary>Use an authenticator code</summary>
          <Input
            id="login-mfa"
            label="Authenticator code"
            inputMode="numeric"
            autoComplete="one-time-code"
            value={mfaCode}
            onChange={(event) => setMfaCode(event.target.value)}
            maxLength={6}
          />
        </details>
        <Button id="login-submit" type="submit" loading={loading} size="lg" className="w-full">
          Sign In
        </Button>

        <p className="auth-footer-text">
          New to SignalDesk?{' '}
          <Link to="/register" className="auth-link">
            Sign up
          </Link>
        </p>
      </form>
    </AuthShell>
  )
}

function AuthShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="auth-shell">
      <main className="auth-pane">
        <Link to="/" className="wordmark" aria-label="SignalDesk home">
          <img src="/favicon.svg" alt="" width="34" height="34" />
          SignalDesk
        </Link>
        <div className="auth-card">{children}</div>
      </main>
      <div className="auth-art" aria-hidden="true">
        <div className="art-title">
          <span>SignalDesk / Support workspace</span>
          <h2>
            Every conversation
            <br />
            in good hands.
          </h2>
        </div>
        <svg viewBox="0 0 600 550" fill="none">
          <defs>
            <linearGradient id="beam" x2=".8" y2="1">
              <stop stopColor="#fff" />
              <stop offset="1" stopColor="#81e0ff" />
            </linearGradient>
          </defs>
          {Array.from({ length: 35 }, (_, i) => (
            <path
              key={i}
              d={`M-5 ${190 + i * 9} C 140 ${-100 + i * 16}, 350 ${670 - i * 12}, 610 ${100 + i * 11}`}
              stroke="url(#beam)"
              opacity=".5"
            />
          ))}
          <g transform="translate(136 95) rotate(-10 110 90)">
            <path
              fill="url(#beam)"
              d="M0 46Q0 0 48 0H190Q238 0 238 48V122Q238 172 190 172H100L37 218V170Q0 163 0 121Z"
            />
            {[67, 118, 169].map((x) => (
              <circle key={x} cx={x} cy="86" r="14" fill="#2460df" />
            ))}
          </g>
          <g transform="translate(284 207) rotate(10 89 72)">
            <path
              fill="#bdf6b7"
              d="M0 36Q0 0 36 0H142Q178 0 178 36V100Q178 136 145 136V176L92 136H36Q0 136 0 100Z"
            />
            <path
              d="m57 68 21 21 42-44"
              stroke="#104693"
              strokeWidth="14"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          </g>
          <path
            d="M417 47v40m-20-20h40M105 331v30m-15-15h30"
            stroke="white"
            strokeWidth="5"
            strokeLinecap="round"
          />
        </svg>
      </div>
    </div>
  )
}

export { AuthShell }
