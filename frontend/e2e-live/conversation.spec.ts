import { expect, test } from '@playwright/test'

test('agent creates a ticket, emails the customer and handles a follow-up', async ({ page, request }) => {
  const mail = process.env.SIGNALDESK_TEST_MAILPIT
  test.skip(!mail, 'Requires isolated Mailpit and enabled email worker')
  const org = 'conversation-' + Date.now()
  const email = org + '@example.test'
  const password = 'LocalConversation9!'
  const base = '/api/v1/'
  const register = await page.request.post(base + 'auth/register-organization', {
    data: {
      organizationSlug: org,
      organizationName: 'Conversation test',
      fullName: 'Test manager',
      email: 'manager@example.test',
      password,
    },
  })
  expect(register.status()).toBe(201)
  const admin = await register.json()
  const customer = await page.request.post(base + 'customers/', {
    data: { name: 'Casey Lee', email, company: 'Test', tier: 'Standard' },
  })
  expect(customer.status()).toBe(201)
  const customerId = (await customer.json()).data.id
  const invite = await page.request.post(base + 'organization/users/invite', {
    data: { fullName: 'Casey Lee', role: 'Customer', email, customerId },
  })
  expect(invite.status()).toBe(202)
  async function delivery(subject: string) {
    const messages = async () => {
      const response = await request.get(mail + '/api/v1/messages')
      const { messages } = await response.json()
      return messages.filter(
        (m: { Subject: string; To: { Address: string }[] }) =>
          m.To[0]?.Address === email && m.Subject.includes(subject),
      )
    }
    await expect.poll(async () => (await messages()).length, { timeout: 20000 }).toBe(1)
    const message = await request.get(mail + '/api/v1/message/' + (await messages())[0].ID)
    return (await message.json()).Text as string
  }
  const invitation = await delivery('invited')
  const token = new URL(invitation.match(/http[^\s]+/)![0]).searchParams.get('token')
  const activation = await request.post(base + 'auth/set-password', { data: { token, password } })
  expect(activation.ok()).toBeTruthy()
  await page.goto('/login')
  await page.fill('#login-org-slug', org)
  await page.fill('#login-email', admin.user.email)
  await page.fill('#login-password', password)
  await page.click('#login-submit')
  await page.click('#create-ticket-btn')
  await page.getByRole('dialog').getByLabel('Customer', { exact: true }).selectOption(customerId)
  await page.fill('#ticket-subject', 'Billing question')
  await page.fill('#ticket-description', 'Where is my invoice?')
  await page.click('#ticket-submit')
  await page.getByText('Billing question').click()
  await page.locator('#reply-body').waitFor()
  const id = page.url().split('/').pop()
  const ticketUrl = base + 'tickets/' + id
  const read = async () => (await (await page.request.get(ticketUrl)).json()).data
  const ticket = await read()
  expect(ticket.version).toBeGreaterThan(0)
  await page.click('#btn-start')
  await expect(page.getByText('In Progress', { exact: true })).toBeVisible()
  const stale = await page.request.put(ticketUrl + '/assignment', {
    headers: { 'If-Match': '"' + ticket.version + '"' },
    data: { agentId: admin.user.id },
  })
  expect(stale.status()).toBe(409)
  await page.getByRole('button', { name: /internal note/i }).click()
  await page.fill('#reply-body', 'Private context')
  await page.click('#send-reply')
  await expect(page.getByText('Private context', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: /reply to customer/i }).click()
  await page.fill('#reply-body', 'Your invoice is under Billing.')
  await page.click('#send-reply')
  const text = await delivery('New reply')
  expect(text).toContain('Your invoice is under Billing.')
  expect(text).toContain('/portal?ticket=' + id)
  expect(text).not.toContain('Private context')
  await page.click('#btn-resolve')
  await page.fill('#resolve-category', 'Guidance')
  await page.fill('#resolve-notes', 'Showed "Billing"\nCustomer notified.')
  await page.getByRole('dialog').getByRole('button', { name: 'Resolve' }).click()
  await expect(page.locator('#btn-reopen')).toBeVisible()
  await page.getByRole('button', { name: 'Sign out' }).click()
  await page.waitForURL('**/login')
  await page.goto('/portal?ticket=' + id)
  await page.fill('#login-org-slug', org)
  await page.fill('#login-email', email)
  await page.fill('#login-password', password)
  await page.click('#login-submit')
  await expect(page.getByText('Your invoice is under Billing.')).toBeVisible()
  await expect(page.getByText('Private context')).toHaveCount(0)
  await page.getByRole('button', { name: '4', exact: true }).click()
  await expect(page.getByText(/thank you for rating/i)).toBeVisible()
  await page.setInputFiles('#file', {
    name: 'details.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('Test details'),
  })
  await expect(page.getByText('File shared with support.')).toBeVisible()
  await page.setViewportSize({ width: 390, height: 844 })
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390)
  await page.fill('#portal-reply', 'The invoice is still missing.')
  await page.getByRole('button', { name: 'Reopen and send reply' }).click()
  await expect(page.getByRole('article').getByText('The invoice is still missing.')).toBeVisible()
  expect((await (await page.request.get(base + 'portal/tickets/' + id)).json()).status).toBe('InProgress')
})
