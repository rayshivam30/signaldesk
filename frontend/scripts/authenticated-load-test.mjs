import { performance } from 'node:perf_hooks'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'

const api = new URL(process.env.SIGNALDESK_API_URL ?? 'http://localhost:5141')
const organizationSlug = process.env.SD_LOADTEST_ORG
const email = process.env.SD_LOADTEST_EMAIL
const password = process.env.SD_LOADTEST_PASSWORD
const iterations = Number(process.env.SD_LOADTEST_ITERATIONS ?? 20)
const thresholdMs = Number(process.env.SD_LOADTEST_P95_MS ?? 150)
if (!organizationSlug || !email || !password) {
  throw new Error('Set SD_LOADTEST_ORG, SD_LOADTEST_EMAIL, and SD_LOADTEST_PASSWORD for a dedicated load-test organization.')
}
if (!Number.isInteger(iterations) || iterations < 1 || iterations > 500) throw new Error('SD_LOADTEST_ITERATIONS must be 1-500.')

const json = async (path, options = {}) => {
  const response = await fetch(new URL(path, api), { ...options, headers: { 'Content-Type': 'application/json', ...(options.headers ?? {}) } })
  const body = await response.json().catch(() => ({}))
  if (!response.ok) throw new Error(`${options.method ?? 'GET'} ${path} returned ${response.status}: ${JSON.stringify(body)}`)
  return body
}

const loginResponse = await fetch(new URL('/api/v1/auth/login', api), {
  method: 'POST', headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ organizationSlug, email, password }),
})
const login = await loginResponse.json()
if (!loginResponse.ok) throw new Error(`Login returned ${loginResponse.status}: ${JSON.stringify(login)}`)
const accessCookie = loginResponse.headers.getSetCookie().find(value => value.startsWith('sd_access='))
const token = accessCookie?.slice('sd_access='.length).split(';', 1)[0]
if (!token) throw new Error('Login response did not include the HttpOnly access cookie.')
const headers = { Authorization: `Bearer ${token}` }
const connection = new HubConnectionBuilder()
  .withUrl(new URL('/hubs/tickets', api).toString(), { accessTokenFactory: () => token })
  .withAutomaticReconnect()
  .configureLogging(LogLevel.Error)
  .build()
await connection.start()

const samples = { createMs: [], listMs: [], updateMs: [], signalRMs: [] }
const runId = `${Date.now()}-${Math.random().toString(16).slice(2)}`
try {
  for (let index = 0; index < iterations; index++) {
    const suffix = `${runId}-${index}`
    const customer = await json('/api/v1/customers/', {
      method: 'POST', headers,
      body: JSON.stringify({ email: `load-${suffix}@example.test`, name: `Load ${suffix}`, company: 'Isolated load test', tier: 'Standard' }),
    })
    const ticketStart = performance.now()
    const created = await json('/api/v1/tickets/', {
      method: 'POST', headers,
      body: JSON.stringify({ customerId: customer.data.id, subject: `Load test ${suffix}`, description: 'Synthetic isolated performance record.', priority: 'Low' }),
    })
    const ticket = created.data
    samples.createMs.push(performance.now() - ticketStart)

    const listStart = performance.now()
    await json('/api/v1/tickets/?page=1&pageSize=20', { headers })
    samples.listMs.push(performance.now() - listStart)

    const delivery = new Promise((resolve, reject) => {
      const timeout = setTimeout(() => reject(new Error(`SignalR update timed out for ${ticket.id}`)), 5000)
      const handler = event => {
        if (event.ticketId !== ticket.id) return
        clearTimeout(timeout)
        connection.off('TicketChanged', handler)
        resolve(performance.now())
      }
      connection.on('TicketChanged', handler)
    })
    const updateStart = performance.now()
    await json(`/api/v1/tickets/${ticket.id}/messages`, {
      method: 'POST', headers,
      body: JSON.stringify({ messageType: 'AgentReply', body: `Synthetic update ${suffix}` }),
    })
    samples.updateMs.push(performance.now() - updateStart)
    samples.signalRMs.push((await delivery) - updateStart)
  }
} finally {
  await connection.stop()
}

const percentile = (values, fraction) => {
  const sorted = [...values].sort((a, b) => a - b)
  return Number(sorted[Math.min(Math.ceil(sorted.length * fraction) - 1, sorted.length - 1)].toFixed(2))
}
const summary = Object.fromEntries(Object.entries(samples).map(([name, values]) => [name, { count: values.length, p50: percentile(values, .5), p95: percentile(values, .95), max: Number(Math.max(...values).toFixed(2)) }]))
console.log(JSON.stringify({ api: api.origin, organizationSlug, iterations, thresholds: { apiP95Ms: thresholdMs, signalRP95Ms: Number(process.env.SD_SIGNALR_P95_MS ?? 500) }, summary }, null, 2))
if (summary.createMs.p95 > thresholdMs || summary.listMs.p95 > thresholdMs || summary.updateMs.p95 > thresholdMs || summary.signalRMs.p95 > Number(process.env.SD_SIGNALR_P95_MS ?? 500)) process.exitCode = 1
