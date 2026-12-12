import { expect, test } from '@playwright/test'

const api = process.env.SIGNALDESK_API_URL ?? 'http://localhost:5141'

test('customer-facing browser registers and authenticates through the live API cookie session', async ({
  page,
}) => {
  const runId = `${Date.now()}-${Math.random().toString(16).slice(2)}`
  const email = `browser-${runId}@example.test`
  await page.goto('/register')
  await page.getByLabel('Organization Name').fill(`Browser E2E ${runId}`)
  await page.getByLabel('Organization Slug').fill(`browser-e2e-${runId}`)
  await page.getByLabel('Your Name').fill('Browser E2E Admin')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill('BrowserE2e!Password2026')
  await page.getByRole('button', { name: 'Create Organization' }).click()
  await expect(page.getByRole('heading', { name: 'Ticket Queue' })).toBeVisible()
  const session = await page.evaluate(async () => {
    const response = await fetch('/api/v1/auth/me', { credentials: 'include' })
    return {
      status: response.status,
      me: await response.json(),
      cookie: document.cookie,
      legacyToken: localStorage.getItem('sd_token'),
    }
  })
  expect(session.status).toBe(200)
  expect(session.me.email).toBe(email)
  expect(session.cookie).not.toContain('sd_access')
  expect(session.legacyToken).toBeNull()
})

test('register, create, reply, assign, and resolve through the live API', async ({ request }) => {
  const runId = `${Date.now()}-${Math.random().toString(16).slice(2)}`
  const registered = await request.post(`${api}/api/v1/auth/register-organization`, {
    data: {
      organizationName: `Live E2E ${runId}`,
      organizationSlug: `live-e2e-${runId}`,
      fullName: 'Live E2E Admin',
      email: `e2e-${runId}@example.test`,
      password: 'LiveE2e!Password2026',
    },
  })
  expect(registered.status()).toBe(201)
  const auth = await registered.json()
  expect(auth.accessToken).toBeUndefined()
  const cookies = (await registered.headersArray()).filter(
    (header) => header.name.toLowerCase() === 'set-cookie',
  )
  expect(
    cookies.some((header) => header.value.startsWith('sd_access=') && /httponly/i.test(header.value)),
  ).toBeTruthy()
  expect(
    cookies.some((header) => header.value.startsWith('sd_refresh=') && /httponly/i.test(header.value)),
  ).toBeTruthy()

  const firstRefresh = await request.post(`${api}/api/v1/auth/refresh`)
  expect(firstRefresh.ok()).toBeTruthy()
  expect(
    (await firstRefresh.headersArray()).some(
      (header) => header.name.toLowerCase() === 'set-cookie' && header.value.startsWith('sd_refresh='),
    ),
  ).toBeTruthy()

  const customerResponse = await request.post(`${api}/api/v1/customers/`, {
    data: {
      email: `customer-${runId}@example.test`,
      name: 'Live E2E Customer',
      company: 'Test',
      tier: 'Standard',
    },
  })
  expect(customerResponse.status()).toBe(201)
  const customer = (await customerResponse.json()).data

  const created = await request.post(`${api}/api/v1/tickets/`, {
    data: {
      customerId: customer.id,
      subject: `Live lifecycle ${runId}`,
      description: 'Created against the migrated CI database.',
      priority: 'Medium',
    },
  })
  expect(created.status()).toBe(201)
  const ticket = (await created.json()).data
  expect(ticket.version).toBeGreaterThan(0)

  const reply = await request.post(`${api}/api/v1/tickets/${ticket.id}/messages`, {
    data: { messageType: 'AgentReply', body: 'We are investigating this live test ticket.' },
  })
  expect(reply.status()).toBe(201)

  const assigned = await request.put(`${api}/api/v1/tickets/${ticket.id}/assignment`, {
    data: { agentId: auth.user.id, teamId: null },
  })
  expect(assigned.ok()).toBeTruthy()

  const resolved = await request.post(`${api}/api/v1/tickets/${ticket.id}/resolve`, {
    data: { resolutionCategory: 'Resolved', resolutionNotes: 'Live E2E completed.' },
  })
  expect(resolved.ok()).toBeTruthy()
  expect((await resolved.json()).data.status).toBe('Resolved')

  const loggedOut = await request.post(`${api}/api/v1/auth/logout`)
  expect(loggedOut.ok()).toBeTruthy()
  expect((await request.get(`${api}/api/v1/auth/me`)).status()).toBe(401)
})
