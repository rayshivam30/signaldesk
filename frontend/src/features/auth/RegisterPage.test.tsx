import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router-dom'
import { RegisterPage } from './RegisterPage'

// Mock the auth API and store
vi.mock('@/api/auth', () => ({
  authApi: {
    registerOrganization: vi.fn(),
  },
}))

vi.mock('@/stores/authStore', () => ({
  useAuthStore: vi.fn(() => ({
    setAuth: vi.fn(),
    isAuthenticated: false,
    user: null,
  })),
}))

const mockNavigate = vi.fn()
vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual('react-router-dom')
  return { ...actual, useNavigate: () => mockNavigate }
})

import { authApi } from '@/api/auth'
import { useAuthStore } from '@/stores/authStore'

function renderPage() {
  return render(
    <MemoryRouter>
      <RegisterPage />
    </MemoryRouter>,
  )
}

describe('RegisterPage', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('renders all required form fields', () => {
    renderPage()
    expect(screen.getByLabelText(/organization name/i)).toBeInTheDocument()
    expect(screen.getByLabelText(/organization slug/i)).toBeInTheDocument()
    expect(screen.getByLabelText(/your name/i)).toBeInTheDocument()
    expect(screen.getByLabelText(/email/i)).toBeInTheDocument()
    expect(screen.getByLabelText(/password/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /create organization/i })).toBeInTheDocument()
  })

  it('auto-generates slug from organization name', async () => {
    renderPage()
    const orgNameInput = screen.getByLabelText(/organization name/i)
    const slugInput = screen.getByLabelText(/organization slug/i)
    await userEvent.type(orgNameInput, 'Acme Corp!')
    expect(slugInput).toHaveValue('acme-corp')
  })

  it('shows a link to the login page', () => {
    renderPage()
    expect(screen.getByRole('link', { name: /sign in/i })).toBeInTheDocument()
  })

  it('submits the form and navigates to /tickets on success', async () => {
    const mockSetAuth = vi.fn()
    vi.mocked(useAuthStore).mockReturnValue({
      setAuth: mockSetAuth,
      isAuthenticated: false,
      user: null,
    } as ReturnType<typeof useAuthStore>)

    vi.mocked(authApi.registerOrganization).mockResolvedValueOnce({
      data: {
        expiresAt: '2026-12-01T00:00:00Z',
        user: {
          id: 'u1',
          organizationId: 'o1',
          email: 'jane@acme.com',
          fullName: 'Jane Smith',
          role: 'OrganizationAdmin',
          status: 'Active',
        },
      },
    } as never)

    renderPage()

    await userEvent.type(screen.getByLabelText(/organization name/i), 'Acme Corp')
    await userEvent.type(screen.getByLabelText(/your name/i), 'Jane Smith')
    await userEvent.type(screen.getByLabelText(/email/i), 'jane@acme.com')
    await userEvent.type(screen.getByLabelText(/password/i), 'supersecurepassword123')
    await userEvent.click(screen.getByRole('button', { name: /create organization/i }))

    await waitFor(() => {
      expect(authApi.registerOrganization).toHaveBeenCalledWith(
        expect.objectContaining({
          organizationName: 'Acme Corp',
          email: 'jane@acme.com',
          fullName: 'Jane Smith',
        }),
      )
      expect(mockSetAuth).toHaveBeenCalled()
      expect(mockNavigate).toHaveBeenCalledWith('/tickets')
    })
  })

  it('displays an error message on registration failure', async () => {
    vi.mocked(authApi.registerOrganization).mockRejectedValueOnce({
      response: { data: { title: 'An organization with that slug already exists.' } },
    })

    renderPage()

    await userEvent.type(screen.getByLabelText(/organization name/i), 'Acme Corp')
    await userEvent.type(screen.getByLabelText(/your name/i), 'Jane Smith')
    await userEvent.type(screen.getByLabelText(/email/i), 'jane@acme.com')
    await userEvent.type(screen.getByLabelText(/password/i), 'supersecurepassword123')
    await userEvent.click(screen.getByRole('button', { name: /create organization/i }))

    await waitFor(() => {
      expect(screen.getByText(/already exists/i)).toBeInTheDocument()
    })
  })
})
