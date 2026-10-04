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
  const [error, setError]     = useState('')
  const [loading, setLoading] = useState(false)

  function handleChange(field: keyof typeof form, value: string) {
    setForm(prev => {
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
      const { accessToken, user } = res.data
      setAuth(accessToken, user)
      navigate('/tickets')
    } catch (err) {
      setError(getApiError(err))
    } finally {
      setLoading(false)
    }
  }

  return (
    <AuthShell>
      <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        <div style={{ textAlign: 'center', marginBottom: '0.25rem' }}>
          <div style={{ fontSize: '2rem', marginBottom: '0.5rem' }}>📡</div>
          <h1 style={{
            fontSize: '1.5rem', fontWeight: 800,
            background: 'linear-gradient(135deg, #a78bfa 0%, #22d3ee 100%)',
            WebkitBackgroundClip: 'text', WebkitTextFillColor: 'transparent',
            backgroundClip: 'text',
          }}>Create your organization</h1>
          <p style={{ fontSize: '0.82rem', color: 'var(--text-muted)', marginTop: '4px' }}>
            Set up SignalDesk for your team
          </p>
        </div>

        {error && (
          <div style={{
            padding: '10px 14px', borderRadius: 'var(--radius-sm)',
            background: 'rgba(248,113,113,0.1)', border: '1px solid rgba(248,113,113,0.25)',
            color: '#f87171', fontSize: '0.84rem',
          }}>{error}</div>
        )}

        <Input id="reg-org-name" label="Organization Name" value={form.organizationName}
          onChange={(e) => handleChange('organizationName', e.target.value)}
          placeholder="Acme Corp" required />

        <Input id="reg-org-slug" label="Organization Slug"
          value={form.organizationSlug}
          onChange={(e) => handleChange('organizationSlug', e.target.value)}
          placeholder="acme-corp"
          hint="Used to identify your workspace (lowercase, hyphens only)"
          required />

        <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
          <Input id="reg-full-name" label="Your Name" value={form.fullName}
            onChange={(e) => handleChange('fullName', e.target.value)}
            placeholder="Jane Smith" required />
          <Input id="reg-email" label="Email" type="email" value={form.email}
            onChange={(e) => handleChange('email', e.target.value)}
            placeholder="jane@acme.com" required />
        </div>

        <Input id="reg-password" label="Password" type="password" value={form.password}
          onChange={(e) => handleChange('password', e.target.value)}
          placeholder="Min 12 characters"
          hint="Between 12 and 128 characters"
          required />

        <Button id="reg-submit" type="submit" loading={loading} size="lg" style={{ width: '100%', marginTop: '0.25rem' }}>
          Create Organization
        </Button>

        <p style={{ textAlign: 'center', fontSize: '0.82rem', color: 'var(--text-muted)' }}>
          Already have an account?{' '}
          <Link to="/login" style={{ color: 'var(--accent)', fontWeight: 600 }}>Sign in</Link>
        </p>
      </form>
    </AuthShell>
  )
}
