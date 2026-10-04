import axios from 'axios'
import { useAuthStore } from '@/stores/authStore'

const API_BASE = '/api/v1'

export const apiClient = axios.create({
  baseURL: API_BASE,
  withCredentials: true,
  headers: { 'Content-Type': 'application/json' },
})

let refreshPromise: Promise<string | undefined> | null = null

apiClient.interceptors.response.use(
  response => response,
  async error => {
    const config = error.config as (typeof error.config & { _didRefresh?: boolean }) | undefined
    const url = config?.url ?? ''
    const isSessionEndpoint = ['/auth/login', '/auth/register-organization', '/auth/refresh', '/auth/logout']
      .some(path => url.includes(path))
    if (error.response?.status !== 401 || !config || isSessionEndpoint || config._didRefresh) {
      return Promise.reject(error)
    }

    config._didRefresh = true
    try {
      refreshPromise ??= apiClient.post<{ expiresAt: string }>('/auth/refresh')
        .then(response => response.data.expiresAt)
        .finally(() => { refreshPromise = null })
      const expiresAt = await refreshPromise
      const user = useAuthStore.getState().user
      if (user && expiresAt) useAuthStore.getState().setAuth(user, expiresAt)
      return await apiClient.request(config)
    } catch {
      useAuthStore.getState().clearAuth()
      if (window.location.pathname !== '/login') window.location.assign('/login')
      return Promise.reject(error)
    }
  },
)
