import { fireEvent, render, screen } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router-dom'
import { it, expect, vi } from 'vitest'
import { AiPanel } from './AiPanel'
import { apiClient } from '@/api/client'

vi.mock('@/api/client', () => ({ apiClient: { post: vi.fn().mockResolvedValue({}) } }))
vi.mock('@/api/tickets', () => ({ ticketsApi: { getAiRuns: vi.fn() } }))

it.each([
  { id: 'guide', title: 'Billing guide', version: 3 },
  { Id: 'guide', Title: 'Billing guide', Version: 3 },
])('links current and legacy sources and inserts editable text only on request', async (source) => {
  const insert = vi.fn()
  const query = new QueryClient({ defaultOptions: { queries: { staleTime: Infinity } } })
  query.setQueryData(['ticket-ai-runs', 'ticket'], {
    data: {
      data: [
        {
          id: 'run',
          status: 'Completed',
          parsedOutputJson: JSON.stringify({
            suggestedResponseDraft: 'Check [Article:guide] [Article:missing]',
            knowledgeSources: [source],
          }),
        },
      ],
    },
  })
  render(
    <QueryClientProvider client={query}>
      <MemoryRouter>
        <AiPanel ticketId="ticket" insert={insert} />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  expect(screen.getByRole('link', { name: /billing guide/i })).toHaveAttribute('href', '/knowledge/guide')
  expect(insert).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'Insert draft' }))
  expect(insert).toHaveBeenCalledWith('run', 'Check Billing guide')
  expect(apiClient.post).toHaveBeenCalledWith('/tickets/ticket/ai-runs/run/feedback', { verdict: 'Inserted' })
})
