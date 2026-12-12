import axios from 'axios'

let renewal: Promise<string> | undefined

export function renewSession() {
  renewal ??= axios
    .post<{ expiresAt: string }>('/api/v1/auth/refresh', null, { withCredentials: true })
    .then((response) => response.data.expiresAt)
    .finally(() => {
      renewal = undefined
    })
  return renewal
}
