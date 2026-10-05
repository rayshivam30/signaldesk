import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi, beforeEach } from 'vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router-dom'
import { AnalyticsPage } from './AnalyticsPage'

vi.mock('@/api/analytics', () => ({
  analyticsApi: {
    overview: vi.fn(),
  },
}))

// AppLayout uses auth + org stores — stub them out
vi.mock('@/stores/authStore', () => ({
  useAuthStore: vi.fn(() => ({ user: { fullName: 'Agent', role: 'SupportAgent' }, isAuthenticated: true })),
}))
vi.mock('@/stores/orgStore', () => ({
  useOrgStore: vi.fn(() => ({ timezone: 'UTC', name: 'Test Org', loaded: true, fetchSettings: vi.fn() })),
}))
vi.mock('@/hooks/useTicketRealtime', () => ({
  useTicketRealtime: vi.fn(() => ({ connectionState: 'connected', typingAgent: null, setTyping: vi.fn(), onlineAgentCount: 1 })),
}))

import { analyticsApi } from '@/api/analytics'
import type { AnalyticsOverview } from '@/api/analytics'

const mockReport: AnalyticsOverview = {
  from: '2026-09-05',
  to: '2026-10-05',
  totalTickets: 42,
  byStatus: [
    { status: 'Open', count: 10 },
    { status: 'Resolved', count: 32 },
  ],
  dailyVolume: [
    { date: '2026-10-01', count: 5 },
    { date: '2026-10-02', count: 8 },
  ],
  slaHitRate: 0.9,
  resolvedWithSlaCount: 29,
  averageFirstResponseMinutes: 45,
  agentLoad: [
    { agentId: 'a1', agentName: 'Alice', count: 20 },
    { agentId: 'a2', agentName: 'Bob', count: 22 },
  ],
}

function renderPage() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={qc}>
      <MemoryRouter>
        <AnalyticsPage />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('AnalyticsPage', () => {
  beforeEach(() => vi.clearAllMocks())

  it('renders the page heading', async () => {
    vi.mocked(analyticsApi.overview).mockResolvedValueOnce({ data: mockReport } as never)
    renderPage()
    expect(screen.getByRole('heading', { name: /analytics/i })).toBeInTheDocument()
  })

  it('shows a loading spinner initially', () => {
    vi.mocked(analyticsApi.overview).mockReturnValueOnce(new Promise(() => {}) as never)
    renderPage()
    expect(screen.getByRole('status')).toBeInTheDocument()
  })

  it('renders key metric cards after load', async () => {
    vi.mocked(analyticsApi.overview).mockResolvedValueOnce({ data: mockReport } as never)
    renderPage()
    await waitFor(() => expect(screen.getByText('42')).toBeInTheDocument())
    expect(screen.getByText('90%')).toBeInTheDocument()
    expect(screen.getByText('45 min')).toBeInTheDocument()
  })

  it('renders tickets by status list', async () => {
    vi.mocked(analyticsApi.overview).mockResolvedValueOnce({ data: mockReport } as never)
    renderPage()
    await waitFor(() => expect(screen.getByText('Open')).toBeInTheDocument())
    expect(screen.getByText('Resolved')).toBeInTheDocument()
  })

  it('renders agent workload list', async () => {
    vi.mocked(analyticsApi.overview).mockResolvedValueOnce({ data: mockReport } as never)
    renderPage()
    await waitFor(() => expect(screen.getByText('Alice')).toBeInTheDocument())
    expect(screen.getByText('Bob')).toBeInTheDocument()
  })

  it('shows empty state when totalTickets is 0', async () => {
    vi.mocked(analyticsApi.overview).mockResolvedValueOnce({
      data: { ...mockReport, totalTickets: 0 },
    } as never)
    renderPage()
    await waitFor(() =>
      expect(screen.getByText(/no tickets in this period/i)).toBeInTheDocument(),
    )
  })

  it('shows error state and retry button on fetch failure', async () => {
    vi.mocked(analyticsApi.overview).mockRejectedValueOnce(new Error('network error'))
    renderPage()
    await waitFor(() =>
      expect(screen.getByText(/analytics could not be loaded/i)).toBeInTheDocument(),
    )
    expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument()
  })

  it('refetches data when retry is clicked', async () => {
    vi.mocked(analyticsApi.overview)
      .mockRejectedValueOnce(new Error('fail'))
      .mockResolvedValueOnce({ data: mockReport } as never)
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /try again/i }))
    await waitFor(() => expect(screen.getByText('42')).toBeInTheDocument())
  })
})
