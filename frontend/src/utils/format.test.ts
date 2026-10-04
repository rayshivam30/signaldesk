import { describe, expect, it } from 'vitest'
import { getApiError } from './format'

describe('getApiError', () => {
  it('explains optimistic concurrency conflicts', () => {
    expect(getApiError({ response: { status: 409, data: { detail: 'Reload this ticket.' } } }))
      .toBe('Reload this ticket.')
  })

  it('surfaces validation details and falls back for unknown errors', () => {
    expect(getApiError({ response: { status: 400, data: { errors: { Subject: ['Subject is required.'] } } } }))
      .toBe('Subject is required.')
    expect(getApiError(null)).toBe('An unknown error occurred.')
  })
})
