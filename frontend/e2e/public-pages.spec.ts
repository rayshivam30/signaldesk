import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

test('a failed sign-in offers a local demo fill without submitting or changing passwords silently', async ({ page }) => {
  let submitted: string | undefined
  await page.route('**/api/v1/auth/login', async route => {
    submitted = route.request().postDataJSON().password
    await route.fulfill({ status: 401 })
  })
  await page.goto('/login')
  await page.fill('#login-org-slug', 'sample')
  await page.fill('#login-email', 'me@example.test')
  await page.fill('#login-password', 'typed password ')
  await page.click('#login-submit')
  await expect(page.getByRole('alert')).toContainText('space')
  expect(submitted).toBe('typed password ')
  await page.getByRole('button', { name: 'Show password' }).click()
  await expect(page.locator('#login-password')).toHaveAttribute('type', 'text')
  await page.getByRole('button', { name: 'Fill demo account' }).click()
  await expect(page.getByRole('alert')).toHaveCount(0)
  await expect(page.locator('#login-org-slug')).toHaveValue('acme-support')
  await expect(page.locator('#login-email')).toHaveValue('admin@acme-support.demo')
  await expect(page.locator('#login-password')).toHaveAttribute('type', 'password')
  expect(submitted).toBe('typed password ')
  await page.click('#login-submit')
  await expect(page.getByRole('alert')).toContainText('Check your organization slug')
})

test('a visitor can explore sample tickets, sign up or sign in from home', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('link', { name: 'Try the demo' }).click()
  await page.getByRole('button', { name: /My tickets/ }).click()
  await expect(page.getByText('Maya Patel')).toHaveCount(0)
  await page.getByRole('button', { name: /Update billing address/ }).click()
  await expect(page.getByText(/We just moved offices/)).toBeVisible()
  await page.getByRole('button', { name: /Back to queue/ }).click()
  await page.getByRole('link', { name: 'Sign up' }).click()
  await expect(page.locator('#reg-submit')).toBeVisible()
  await page.getByRole('link', { name: 'SignalDesk home' }).click()
  await page.getByRole('link', { name: 'Sign in' }).click()
  await expect(page.locator('#login-submit')).toBeVisible()
})

for (const path of ['/login', '/register']) {
  test(path + ' fits short and tall screens without scrolling', async ({ page }) => {
    await page.goto(path)
    await expect(page.getByRole('button', { name: /Sign In|Create Organization/ })).toBeVisible()
    await page.evaluate(() => document.fonts.ready)
    for (const [width, height] of [[320, 568], [360, 640], [390, 844], [568, 320], [844, 390],
      [768, 1024], [1024, 600], [1280, 720], [1366, 768], [1440, 900]]) {
      await page.setViewportSize({ width, height })
      const size = await page.evaluate(() => ({
        width: document.documentElement.scrollWidth,
        height: document.documentElement.scrollHeight,
      }))
      expect(size, path + ' at ' + width + 'x' + height).toEqual({ width, height })
      await expect(page.locator('.auth-footer-text')).toBeInViewport({ ratio: 1 })
    }
  })
}

for (const path of ['/', '/register']) {
  test(path + ' passes automated accessibility checks', async ({ page }) => {
    await page.goto(path)
    await expect(page.locator('h1')).toBeVisible()
    const scan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
    expect(scan.violations).toEqual([])
  })
}
