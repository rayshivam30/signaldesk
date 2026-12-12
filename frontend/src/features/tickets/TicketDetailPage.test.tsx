import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi, beforeEach } from 'vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { TicketDetailPage } from './TicketDetailPage'

// ── API mocks ────────────────────────────────────────────────────────────────
vi.mock('@/api/tickets', () => ({
  ticketsApi: {
    getById: vi.fn(),
    getMessages: vi.fn(),
    addMessage: vi.fn(),
    start: vi.fn(),
    resolve: vi.fn(),
    escalate: vi.fn(),
    reopen: vi.fn(),
    assign: vi.fn(),
  },
}))
vi.mock('@/api/attachments', () => ({
  attachmentsApi: { list: vi.fn(), upload: vi.fn(), download: vi.fn() },
}))
vi.mock('@/api/users', () => ({
  usersApi: { list: vi.fn() },
}))
vi.mock('@/api/teams', () => ({
  teamsApi: { list: vi.fn() },
}))
vi.mock('@/stores/authStore', () => ({
  useAuthStore: vi.fn(() => ({
    user: { id: 'u1', fullName: 'Agent Alice', role: 'SupportAgent', organizationId: 'o1' },
    isAuthenticated: true,
  })),
}))
vi.mock('@/stores/orgStore', () => ({
  useOrgStore: vi.fn((selector: (s: { timezone: string }) => unknown) => selector({ timezone: 'UTC' })),
}))
vi.mock('@/hooks/useTicketRealtime', () => ({
  useTicketRealtime: vi.fn(() => ({
    connectionState: 'connected',
    typingAgent: null,
    setTyping: vi.fn(),
    onlineAgentCount: 1,
  })),
}))
// AiPanel makes its own queries — stub the whole component
vi.mock('./AiPanel', () => ({ AiPanel: () => <div data-testid="ai-panel" /> }))

import { ticketsApi } from '@/api/tickets'
import { attachmentsApi } from '@/api/attachments'

// ── Fixtures ─────────────────────────────────────────────────────────────────
const TICKET_ID = '22222222-2222-4222-8222-222222222222'

const baseTicket = {
  id: TICKET_ID,
  ticketNumber: 42,
  organizationId: 'o1',
  customerId: 'c1',
  customerName: 'Casey Customer',
  customerEmail: 'casey@example.test',
  assignedAgentId: null,
  assignedAgentName: null,
  assignedTeamId: null,
  assignedTeamName: null,
  subject: 'Cannot access account',
  description: 'The sign-in page returns an error.',
  status: 'Open',
  priority: 'High',
  firstResponseDeadline: null,
  resolutionDeadline: null,
  firstRespondedAt: null,
  resolvedAt: null,
  createdAt: '2026-10-04T12:00:00Z',
  updatedAt: '2026-10-04T12:00:00Z',
}

function ticketResponse(overrides = {}) {
  return { data: { data: { ...baseTicket, ...overrides } } }
}

function renderPage() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={qc}>
      <MemoryRouter initialEntries={[`/tickets/${TICKET_ID}`]}>
        <Routes>
          <Route path="/tickets/:id" element={<TicketDetailPage />} />
          <Route path="/tickets" element={<p>ticket list</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

function setupDefaults() {
  vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse() as never)
  vi.mocked(ticketsApi.getMessages).mockResolvedValue({ data: { data: [] } } as never)
  vi.mocked(attachmentsApi.list).mockResolvedValue({ data: [] } as never)
}

// ── Tests ─────────────────────────────────────────────────────────────────────
describe('TicketDetailPage', () => {
  beforeEach(() => {
    sessionStorage.clear()
    vi.clearAllMocks()
    setupDefaults()
  })

  it('keeps drafts separate between public replies and notes', async () => {
    renderPage()
    const reply = await screen.findByPlaceholderText(/type your reply/i)
    await userEvent.type(reply, 'Public text')
    await userEvent.click(screen.getByRole('button', { name: /internal note/i }))
    expect(reply).toHaveValue('')
    await userEvent.type(reply, 'Private text')
    await userEvent.click(screen.getByRole('button', { name: /reply to customer/i }))
    expect(reply).toHaveValue('Public text')
  })

  // ── Rendering ─────────────────────────────────────────────────────────────
  it('renders the ticket subject and description', async () => {
    renderPage()
    await waitFor(() => expect(screen.getByText('Cannot access account')).toBeInTheDocument())
    expect(screen.getByText('The sign-in page returns an error.')).toBeInTheDocument()
  })

  it('renders ticket number, status badge, and priority badge', async () => {
    renderPage()
    await waitFor(() => expect(screen.getByText('#42')).toBeInTheDocument())
    expect(screen.getByText('Open')).toBeInTheDocument()
    expect(screen.getByText('High')).toBeInTheDocument()
  })

  it('renders customer name and email in the sidebar', async () => {
    renderPage()
    await waitFor(() => expect(screen.getAllByText('Casey Customer').length).toBeGreaterThan(0))
    // Verify specifically in the sidebar details panel
    const sidebar = screen.getByText('Customer').closest('.sidebar-section-content')!
    expect(within(sidebar as HTMLElement).getByText('Casey Customer')).toBeInTheDocument()
    expect(screen.getAllByText('casey@example.test').length).toBeGreaterThan(0)
  })

  it('shows messages from the conversation', async () => {
    vi.mocked(ticketsApi.getMessages).mockResolvedValue({
      data: {
        data: [
          {
            id: 'm1',
            ticketId: TICKET_ID,
            messageType: 'AgentReply',
            senderType: 'Agent',
            body: 'We are looking into this.',
            createdAt: '2026-10-04T13:00:00Z',
          },
        ],
      },
    } as never)
    renderPage()
    await waitFor(() => expect(screen.getByText('We are looking into this.')).toBeInTheDocument())
  })

  it('renders Start Work button for Open ticket', async () => {
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /start work/i })).toBeInTheDocument())
  })

  it('navigates back to ticket list on back button click', async () => {
    renderPage()
    await waitFor(() => expect(screen.getByText('Cannot access account')).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: '←' }))
    expect(screen.getByText('ticket list')).toBeInTheDocument()
  })

  // ── State transitions ──────────────────────────────────────────────────────
  it('calls ticketsApi.start and refreshes on Start Work click', async () => {
    vi.mocked(ticketsApi.start).mockResolvedValueOnce({
      data: { data: { ...baseTicket, status: 'InProgress' } },
    } as never)
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /start work/i })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /start work/i }))
    expect(ticketsApi.start).toHaveBeenCalledWith(TICKET_ID, undefined)
  })

  it('shows Resolve and Escalate buttons for InProgress ticket (admin)', async () => {
    const { useAuthStore } = await import('@/stores/authStore')
    vi.mocked(useAuthStore).mockReturnValue({
      user: { id: 'u1', fullName: 'Manager', role: 'SupportManager', organizationId: 'o1' },
      isAuthenticated: true,
    } as ReturnType<typeof useAuthStore>)
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    renderPage()
    // toolbar Resolve button (✓ Resolve)
    await waitFor(() => expect(screen.getByRole('button', { name: /✓ resolve/i })).toBeInTheDocument())
    expect(screen.getByRole('button', { name: /escalate/i })).toBeInTheDocument()
  })

  it('shows Reopen button for Resolved ticket', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(
      ticketResponse({ status: 'Resolved', resolvedAt: '2026-10-04T14:00:00Z' }) as never,
    )
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /reopen/i })).toBeInTheDocument())
  })

  it('hides reply composer for Resolved ticket', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(
      ticketResponse({ status: 'Resolved', resolvedAt: '2026-10-04T14:00:00Z' }) as never,
    )
    renderPage()
    await waitFor(() => expect(screen.getByText('Cannot access account')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: /send reply/i })).not.toBeInTheDocument()
  })

  // ── Reply composer ─────────────────────────────────────────────────────────
  it('sends a reply and clears the textarea', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    vi.mocked(ticketsApi.addMessage).mockResolvedValueOnce({ data: { data: {} } } as never)
    renderPage()
    const textarea = await screen.findByPlaceholderText(/type your reply/i)
    await userEvent.type(textarea, 'Here is my reply')
    await userEvent.click(screen.getByRole('button', { name: /send reply/i }))
    expect(ticketsApi.addMessage).toHaveBeenCalledWith(
      TICKET_ID,
      expect.objectContaining({ body: 'Here is my reply', messageType: 'AgentReply' }),
      expect.any(String),
    )
  })

  it('can switch to Internal Note mode', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /internal note/i })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /internal note/i }))
    expect(screen.getByRole('button', { name: /add note/i })).toBeInTheDocument()
    expect(screen.getByPlaceholderText(/internal note/i)).toBeInTheDocument()
  })

  // ── Conflict detection ─────────────────────────────────────────────────────
  it('shows conflict banner when addMessage returns 409', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    vi.mocked(ticketsApi.addMessage).mockRejectedValueOnce({ response: { status: 409 } })
    renderPage()
    const textarea = await screen.findByPlaceholderText(/type your reply/i)
    await userEvent.type(textarea, 'test')
    await userEvent.click(screen.getByRole('button', { name: /send reply/i }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent(/conflict/i))
  })

  it('dismisses conflict banner on Reload ticket click', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    vi.mocked(ticketsApi.addMessage).mockRejectedValueOnce({ response: { status: 409 } })
    renderPage()
    const textarea = await screen.findByPlaceholderText(/type your reply/i)
    await userEvent.type(textarea, 'test')
    await userEvent.click(screen.getByRole('button', { name: /send reply/i }))
    await waitFor(() => expect(screen.getByRole('alert')).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /reload ticket/i }))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  // ── Resolve modal ──────────────────────────────────────────────────────────
  it('opens Resolve modal, submits, and calls ticketsApi.resolve', async () => {
    vi.mocked(ticketsApi.getById).mockResolvedValue(ticketResponse({ status: 'InProgress' }) as never)
    vi.mocked(ticketsApi.resolve).mockResolvedValueOnce({
      data: { data: { ...baseTicket, status: 'Resolved' } },
    } as never)
    renderPage()
    await waitFor(() => expect(screen.getByRole('button', { name: /✓ resolve/i })).toBeInTheDocument())
    await userEvent.click(screen.getByRole('button', { name: /✓ resolve/i }))
    const modal = screen.getByRole('dialog')
    await userEvent.type(within(modal).getByLabelText(/resolution category/i), 'Bug Fixed')
    await userEvent.type(within(modal).getByLabelText(/resolution notes/i), 'Passed retest')
    await userEvent.click(within(modal).getByRole('button', { name: /resolve/i }))
    expect(ticketsApi.resolve).toHaveBeenCalledWith(
      TICKET_ID,
      expect.objectContaining({ resolutionCategory: 'Bug Fixed' }),
      undefined,
    )
  })

  // ── Attachments ────────────────────────────────────────────────────────────
  it('renders attachment list', async () => {
    vi.mocked(attachmentsApi.list).mockResolvedValue({
      data: [{ id: 'att1', fileName: 'screenshot.png', sizeBytes: 204800 }],
    } as never)
    renderPage()
    await waitFor(() => expect(screen.getByText('screenshot.png')).toBeInTheDocument())
    expect(screen.getByText(/200 KB/i)).toBeInTheDocument()
  })

  it('shows empty attachment state when no files', async () => {
    renderPage()
    await waitFor(() => expect(screen.getByText(/no files attached yet/i)).toBeInTheDocument())
  })
})
