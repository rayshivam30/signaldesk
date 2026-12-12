import axios from 'axios'
import { renewSession } from './session'
import { useAuthStore } from '@/stores/authStore'

const API_BASE = '/api/v1'

export const apiClient = axios.create({
  baseURL: API_BASE,
  withCredentials: true,
  headers: { 'Content-Type': 'application/json' },
})

apiClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const config = error.config as (typeof error.config & { _didRefresh?: boolean }) | undefined
    const url = config?.url ?? ''
    const isSessionEndpoint = [
      '/auth/login',
      '/auth/register-organization',
      '/auth/refresh',
      '/auth/logout',
    ].some((path) => url.includes(path))
    if (error.response?.status !== 401 || !config || isSessionEndpoint || config._didRefresh) {
      return Promise.reject(error)
    }

    config._didRefresh = true
    const user = useAuthStore.getState().user
    try {
      const expiresAt = await renewSession()
      if (user !== useAuthStore.getState().user) return Promise.reject(error)
      if (user && expiresAt) useAuthStore.getState().setAuth(user, expiresAt)
      return apiClient.request(config)
    } catch {
      if (user !== useAuthStore.getState().user) return Promise.reject(error)
      useAuthStore.getState().clearAuth()
      if (window.location.pathname !== '/login') {
        window.location.assign(
          '/login' + (window.location.pathname === '/portal' ? window.location.search : ''),
        )
      }
      return Promise.reject(error)
    }
  },
)
