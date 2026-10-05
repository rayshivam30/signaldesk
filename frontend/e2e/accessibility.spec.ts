import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

const user = {
  id: '44444444-4444-4444-8444-444444444444',
  organizationId: '33333333-3333-4333-8333-333333333333',
  email: 'agent@example.test', fullName: 'Test Agent', role: 'SupportAgent', status: 'Active',
}

// OrgSettingsBootstrap fires on every authenticated page — mock it globally
// so it never hits the Vite proxy (which has no backend in e2e).
test.beforeEach(async ({ page }) => {
  await page.route('**/api/v1/organization/settings', route =>
    route.fulfill({ json: { name: 'Test Org', timezone: 'UTC' } }))
  await page.route('**/api/v1/auth/refresh', route =>
    route.fulfill({ json: { expiresAt: new Date(Date.now() + 30 * 60 * 1000).toISOString() } }))
})

test('login form meets WCAG 2.1 A/AA automated checks', async ({ page }) => {
  await page.goto('/login')
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(results.violations).toEqual([])
})

test('ticket queue meets WCAG 2.1 A/AA automated checks on mobile', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.addInitScript((agent) => {
    localStorage.setItem('sd_user', JSON.stringify(agent))
    localStorage.setItem('sd_expires', new Date(Date.now() + 30 * 60 * 1000).toISOString())
  }, user)
  await page.route('**/api/v1/tickets**', route => route.fulfill({ json: { data: [], pagination: { page: 1, pageSize: 20, totalCount: 0, totalPages: 0, hasNextPage: false, hasPreviousPage: false } } }))
  await page.route('**/api/v1/customers**', route => route.fulfill({ json: { data: [], pagination: { page: 1, pageSize: 20, totalCount: 0, totalPages: 0, hasNextPage: false, hasPreviousPage: false } } }))
  await page.route('**/hubs/tickets/**', route => route.abort())
  await page.goto('/tickets')
  await expect(page.getByRole('heading', { name: 'Ticket Queue' })).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(results.violations).toEqual([])
})

test('ticket detail meets WCAG 2.1 A/AA automated checks', async ({ page }) => {
  const id = '22222222-2222-4222-8222-222222222222'
  const ticket = {
    id, ticketNumber: 42, organizationId: user.organizationId, customerId: '11111111-1111-4111-8111-111111111111',
    customerName: 'Casey Customer', customerEmail: 'casey@example.test', assignedAgentId: null, assignedAgentName: null,
    assignedTeamId: null, assignedTeamName: null, subject: 'Cannot access account', description: 'The sign-in page returns an error.',
    status: 'Open', priority: 'High', firstResponseDeadline: null, resolutionDeadline: null, firstRespondedAt: null,
    resolvedAt: null, createdAt: '2026-10-04T12:00:00Z', updatedAt: '2026-10-04T12:00:00Z',
  }
  await page.addInitScript((agent) => {
    localStorage.setItem('sd_user', JSON.stringify(agent))
    localStorage.setItem('sd_expires', new Date(Date.now() + 30 * 60 * 1000).toISOString())
  }, user)
  await page.route(`**/api/v1/tickets/${id}/messages`, route => route.fulfill({ json: { data: [] } }))
  await page.route(`**/api/v1/tickets/${id}/ai-runs`, route => route.fulfill({ json: { data: [] } }))
  await page.route(`**/api/v1/tickets/${id}/attachments`, route => route.fulfill({ json: [] }))
  await page.route(`**/api/v1/tickets/${id}`, route => route.fulfill({ json: { data: ticket } }))
  await page.route('**/api/v1/organization/users**', route => route.fulfill({ json: { data: [] } }))
  await page.route('**/api/v1/teams**', route => route.fulfill({ json: { data: [] } }))
  await page.route('**/hubs/tickets/**', route => route.abort())
  await page.goto(`/tickets/${id}`)
  await expect(page.getByText('Cannot access account')).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(results.violations).toEqual([])
})

test('customer portal meets WCAG 2.1 A/AA automated checks on mobile', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  const portalUser = { ...user, role: 'Customer', fullName: 'Casey Customer' }
  await page.addInitScript((u) => {
    localStorage.setItem('sd_user', JSON.stringify(u))
    localStorage.setItem('sd_expires', new Date(Date.now() + 30 * 60 * 1000).toISOString())
  }, portalUser)
  await page.route('**/api/v1/portal/tickets', route => route.fulfill({ json: [] }))
  await page.route('**/api/v1/auth/logout', route => route.fulfill({ status: 204 }))
  await page.goto('/portal')
  await expect(page.getByRole('heading', { name: 'Your support requests' })).toBeVisible()
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(results.violations).toEqual([])
})
