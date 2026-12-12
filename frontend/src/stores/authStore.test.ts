import { beforeEach, describe, expect, it } from 'vitest'
import { useAuthStore } from './authStore'
import type { UserSummary } from '@/types'

const user: UserSummary = {
  id: 'user-1',
  organizationId: 'org-1',
  email: 'agent@example.test',
  fullName: 'Test Agent',
  role: 'SupportAgent',
  status: 'Active',
}

describe('auth store', () => {
  beforeEach(() => {
    localStorage.clear()
    useAuthStore.getState().clearAuth()
  })

  it('persists a session and exposes its expiry', () => {
    const expiry = new Date(Date.now() + 60_000).toISOString()
    useAuthStore.getState().setAuth(user, expiry)
    expect(useAuthStore.getState()).toMatchObject({ user, expiresAt: expiry, isAuthenticated: true })
    expect(localStorage.getItem('sd_token')).toBeNull()
  })

  it('clears the session from state and storage on logout', () => {
    useAuthStore.getState().setAuth(user)
    sessionStorage.setItem('sd:draft:org-1:user-1:ticket-1', 'private')
    useAuthStore.getState().clearAuth()
    expect(sessionStorage.getItem('sd:draft:org-1:user-1:ticket-1')).toBeNull()
    expect(useAuthStore.getState()).toMatchObject({ user: null, expiresAt: null, isAuthenticated: false })
    expect(localStorage.getItem('sd_token')).toBeNull()
  })
})
