import { test, expect } from '@playwright/test'

test('switching accounts discards the previous customer list and drafts', async ({ page }) => {
  let current = ''
  await page.route('**/api/v1/auth/login', async (route) => {
    current = route.request().postDataJSON().organizationSlug
    await route.fulfill({
      json: {
        user: { id: current, organizationId: current, role: 'Customer', fullName: 'Customer ' + current },
        expiresAt: new Date(Date.now() + 3600000).toISOString(),
      },
    })
  })
  await page.route('**/api/v1/auth/logout', (r) => r.fulfill({ status: 204 }))
  await page.route('**/api/v1/portal/tickets', (r) =>
    r.fulfill({
      json: [
        { id: current, ticketNumber: 1, subject: 'Ticket for ' + current, status: 'Open', priority: 'Low' },
      ],
    }),
  )
  await page.route('**/api/v1/portal/tickets/*', (r) =>
    r.fulfill({
      json: {
        id: current,
        ticketNumber: 1,
        subject: 'Ticket for ' + current,
        status: 'Open',
        priority: 'Low',
        messages: [],
      },
    }),
  )
  const signIn = async (org: string) => {
    await page.fill('#login-org-slug', org)
    await page.fill('#login-email', org + '@example.test')
    await page.fill('#login-password', 'DemoPassword123!')
    await page.click('#login-submit')
    await expect(page.getByText('Ticket for ' + org, { exact: false })).toBeVisible()
  }
  await page.goto('/login')
  await signIn('alpha')
  await page.getByText('Ticket for alpha', { exact: false }).click()
  await page.fill('#portal-reply', 'Private draft')
  await page.getByRole('button', { name: 'Sign out' }).click()
  await signIn('beta')
  await expect(page.getByText('Ticket for alpha', { exact: false })).toHaveCount(0)
  expect(
    await page.evaluate(() => Object.keys(sessionStorage).filter((k) => k.startsWith('sd:draft:'))),
  ).toEqual([])
})
