import { expect, test } from '@playwright/test'

const customerId = '11111111-1111-4111-8111-111111111111'
const ticketId = '22222222-2222-4222-8222-222222222222'

const ticket = {
  id: ticketId,
  ticketNumber: 42,
  organizationId: '33333333-3333-4333-8333-333333333333',
  customerId,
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

async function openTicketQueue(page: import('@playwright/test').Page, failCreate = false) {
  let submittedBody: Record<string, unknown> | undefined
  let created = false
  await page.addInitScript(() => {
    localStorage.setItem(
      'sd_user',
      JSON.stringify({
        id: '44444444-4444-4444-8444-444444444444',
        organizationId: '33333333-3333-4333-8333-333333333333',
        email: 'agent@example.test',
        fullName: 'Test Agent',
        role: 'SupportAgent',
        status: 'Active',
      }),
    )
    localStorage.setItem('sd_expires', new Date(Date.now() + 30 * 60 * 1000).toISOString())
  })

  await page.route('**/api/v1/organization/settings', (route) =>
    route.fulfill({ json: { name: 'Test Org', timezone: 'UTC' } }),
  )
  await page.route('**/api/v1/auth/refresh', (route) =>
    route.fulfill({ json: { expiresAt: new Date(Date.now() + 30 * 60 * 1000).toISOString() } }),
  )
  await page.route('**/api/v1/tickets**', async (route) => {
    if (route.request().method() === 'POST') {
      submittedBody = route.request().postDataJSON() as Record<string, unknown>
      if (failCreate) {
        await route.fulfill({ status: 400, json: { title: 'Customer is no longer available.' } })
        return
      }
      created = true
      await route.fulfill({ status: 201, json: { data: ticket } })
      return
    }
    await route.fulfill({
      json: {
        data: created ? [ticket] : [],
        pagination: {
          page: 1,
          pageSize: 20,
          totalCount: created ? 1 : 0,
          totalPages: 1,
          hasNextPage: false,
          hasPreviousPage: false,
        },
      },
    })
  })
  await page.route('**/api/v1/customers**', async (route) => {
    expect(new URL(route.request().url()).searchParams.get('page')).toBe('1')
    await route.fulfill({
      json: { data: [{ id: customerId, name: 'Casey Customer', email: 'casey@example.test' }] },
    })
  })
  await page.route('**/hubs/tickets/**', (route) => route.abort())

  await page.goto('/tickets')
  await expect(page.getByRole('heading', { name: 'Ticket Queue' })).toBeVisible()
  return () => submittedBody
}

test('agent creates a ticket and sees it in the queue', async ({ page }) => {
  const getSubmittedBody = await openTicketQueue(page)

  await page.getByRole('button', { name: 'New Ticket' }).click()
  const form = page.getByRole('dialog')
  await form.locator('select').first().selectOption(customerId)
  await page.locator('#ticket-subject').fill(ticket.subject)
  await page.locator('textarea').fill(ticket.description)
  await form.locator('select').nth(1).selectOption('High')
  await page.getByRole('button', { name: 'Create Ticket' }).click()

  await expect(page.getByText(ticket.subject)).toBeVisible()
  expect(getSubmittedBody()).toMatchObject({
    customerId,
    subject: ticket.subject,
    description: ticket.description,
    priority: 'High',
  })
})

test('ticket creation errors stay visible and keep the form open', async ({ page }) => {
  await openTicketQueue(page, true)

  await page.getByRole('button', { name: 'New Ticket' }).click()
  await page.getByRole('dialog').locator('select').first().selectOption(customerId)
  await page.locator('#ticket-subject').fill(ticket.subject)
  await page.locator('#ticket-description').fill(ticket.description)
  await page.getByRole('button', { name: 'Create Ticket' }).click()

  await expect(page.getByText('Customer is no longer available.')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Create New Ticket' })).toBeVisible()
})
