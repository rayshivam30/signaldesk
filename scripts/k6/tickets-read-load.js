import http from 'k6/http'
import { check, fail, sleep } from 'k6'

const apiUrl = (__ENV.K6_API_URL || 'http://api:8080').replace(/\/$/, '')
const organizationSlug = __ENV.K6_ORGANIZATION_SLUG
const email = __ENV.K6_EMAIL
const password = __ENV.K6_PASSWORD
const vus = Number(__ENV.K6_VUS || 1)
const duration = __ENV.K6_DURATION || '30s'

if (!organizationSlug || !email || !password) {
  throw new Error('Set K6_ORGANIZATION_SLUG, K6_EMAIL, and K6_PASSWORD for a dedicated local or staging test account.')
}
if (!Number.isInteger(vus) || vus < 1 || vus > 10) {
  throw new Error('K6_VUS must be an integer between 1 and 10 for this bounded test.')
}
if (!/^[1-9]\d{0,2}s$/.test(duration) || Number(duration.slice(0, -1)) > 300) {
  throw new Error('K6_DURATION must be seconds from 1s to 300s.')
}

export const options = {
  stages: [
    { duration: '5s', target: vus },
    { duration, target: vus },
    { duration: '5s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{name:tickets-list}': ['p(95)<1000'],
  },
}

export function setup() {
  let healthy = false
  for (let attempt = 0; attempt < 30; attempt++) {
    const response = http.get(`${apiUrl}/health`, { tags: { name: 'health-check' } })
    if (response.status === 200) {
      healthy = true
      break
    }
    sleep(2)
  }
  if (!healthy) fail(`API did not become healthy at ${apiUrl}/health within 60 seconds.`)

  const login = http.post(
    `${apiUrl}/api/v1/auth/login`,
    JSON.stringify({ organizationSlug, email, password }),
    { headers: { 'Content-Type': 'application/json' }, tags: { name: 'login' } },
  )
  if (!check(login, { 'login succeeds': response => response.status === 200 })) {
    fail(`Login failed with HTTP ${login.status}; check the dedicated test account and API URL.`)
  }
  const accessToken = login.cookies.sd_access?.[0]?.value
  if (!accessToken) fail('Login did not return the access cookie required for authenticated reads.')
  return { accessToken }
}

export default function ({ accessToken }) {
  const tickets = http.get(`${apiUrl}/api/v1/tickets/?page=1&pageSize=20`, {
    headers: { Authorization: `Bearer ${accessToken}` },
    tags: { name: 'tickets-list' },
  })
  check(tickets, { 'ticket list succeeds': response => response.status === 200 })
  sleep(1)
}
