import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { useAuthStore } from '@/stores/authStore'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { getApiError } from '@/utils/format'
import { AuthShell } from './LoginPage'

export function RegisterPage() {
  const navigate = useNavigate()
  const { setAuth } = useAuthStore()

  const [form, setForm] = useState({
    organizationName: '',
    organizationSlug: '',
    fullName: '',
    email: '',
    password: '',
  })
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)

  function handleChange(field: keyof typeof form, value: string) {
    setForm((prev) => {
      const updated = { ...prev, [field]: value }
      // Auto-generate slug from org name
      if (field === 'organizationName') {
        updated.organizationSlug = value
          .toLowerCase()
          .replace(/[^a-z0-9]+/g, '-')
          .replace(/^-|-$/g, '')
          .slice(0, 60)
      }
      return updated
    })
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault()
    setError('')
    setLoading(true)
    try {
      const res = await authApi.registerOrganization(form)
      const { expiresAt, user } = res.data
      setAuth(user, expiresAt)
      navigate('/tickets')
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
          <h1 className="auth-title gradient-text">Create your organization</h1>
          <p className="auth-subtitle">Set up SignalDesk for your team</p>
        </div>

        {error && <div role="alert" className="auth-error">{error}</div>}

        <Input
          id="reg-org-name"
          label="Organization Name"
          value={form.organizationName}
          onChange={(e) => handleChange('organizationName', e.target.value)}
          autoComplete="organization"
          placeholder="Acme Corp"
          required
        />

        <Input
          id="reg-org-slug"
          label="Organization Slug"
          value={form.organizationSlug}
          onChange={(e) => handleChange('organizationSlug', e.target.value)}
          placeholder="acme-corp"
          autoCapitalize="none"
          spellCheck={false}
          required
        />

        <div className="auth-two-col">
          <Input
            id="reg-full-name"
            label="Your Name"
            value={form.fullName}
            onChange={(e) => handleChange('fullName', e.target.value)}
            autoComplete="name"
            placeholder="Jane Smith"
            required
          />
          <Input
            id="reg-email"
            label="Email"
            type="email"
            value={form.email}
            onChange={(e) => handleChange('email', e.target.value)}
            autoComplete="email"
            placeholder="jane@acme.com"
            required
          />
        </div>

        <Input
          id="reg-password"
          label="Password"
          type="password"
          value={form.password}
          onChange={(e) => handleChange('password', e.target.value)}
          placeholder="12 to 128 characters"
          autoComplete="new-password"
          minLength={12}
          maxLength={128}
          required
        />

        <Button id="reg-submit" type="submit" loading={loading} size="lg" className="w-full">
          Create Organization
        </Button>

        <p className="auth-footer-text">
          Already have an account?{' '}
          <Link to="/login" className="auth-link">
            Sign in
          </Link>
        </p>
      </form>
    </AuthShell>
  )
}
