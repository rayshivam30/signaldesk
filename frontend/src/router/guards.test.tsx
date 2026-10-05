import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it } from 'vitest'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import type { UserSummary } from '@/types'
import { useAuthStore } from '@/stores/authStore'
import { AdminRoute, ProtectedRoute } from './guards'

const agent: UserSummary = {
  id: 'agent-1', organizationId: 'org-1', email: 'agent@example.test',
  fullName: 'Test Agent', role: 'SupportAgent', status: 'Active',
}

function renderGuard(path: string, Guard: ComponentType, protectedPath = '/protected') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/login" element={<p>login route</p>} />
        <Route path="/portal" element={<p>portal route</p>} />
        <Route path="/tickets" element={<p>tickets route</p>} />
        <Route element={<Guard />}>
          <Route path={protectedPath} element={<p>protected route</p>} />
        </Route>
      </Routes>
    </MemoryRouter>,
  )
}

describe('route guards', () => {
  beforeEach(() => useAuthStore.getState().clearAuth())

  it('redirects unauthenticated staff from protected pages to login', () => {
    renderGuard('/protected', ProtectedRoute)
    expect(screen.getByText('login route')).toBeInTheDocument()
  })

  it('keeps authenticated agents on staff pages', () => {
    useAuthStore.getState().setAuth(agent)
    renderGuard('/protected', ProtectedRoute)
    expect(screen.getByText('protected route')).toBeInTheDocument()
  })

  it('redirects support agents away from admin pages', () => {
    useAuthStore.getState().setAuth(agent)
    renderGuard('/protected', AdminRoute)
    expect(screen.getByText('tickets route')).toBeInTheDocument()
  })

  it('redirects customers away from staff pages', () => {
    useAuthStore.getState().setAuth({ ...agent, role: 'Customer' })
    renderGuard('/protected', ProtectedRoute)
    expect(screen.getByText('portal route')).toBeInTheDocument()
  })
})
import type { ComponentType } from 'react'
