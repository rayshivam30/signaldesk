import { create } from 'zustand'
import { renewSession } from '@/api/session'
import type { UserSummary } from '@/types'

interface AuthState {
  user: UserSummary | null
  expiresAt: string | null // ISO string, stored so expiry banner can show
  isAuthenticated: boolean
  setAuth: (user: UserSummary, expiresAt?: string) => void
  clearAuth: () => void
}

const USER_KEY = 'sd_user'
const EXPIRES_KEY = 'sd_expires'

// Proactively renew the session this many ms before the token expires.
const PROACTIVE_REFRESH_MS = 2 * 60 * 1000 // 2 minutes

let refreshTimer: ReturnType<typeof setTimeout> | null = null

const loadFromStorage = (): { user: UserSummary | null; expiresAt: string | null } => {
  try {
    const raw = localStorage.getItem(USER_KEY)
    const expiresAt = localStorage.getItem(EXPIRES_KEY)
    const user = raw ? (JSON.parse(raw) as UserSummary) : null

    // Remove tokens written by earlier versions; authentication now uses httpOnly cookies.
    localStorage.removeItem('sd_token')
    return { user, expiresAt }
  } catch {
    return { user: null, expiresAt: null }
  }
}

function scheduleProactiveRefresh(expiresAt: string | null | undefined) {
  if (refreshTimer) {
    clearTimeout(refreshTimer)
    refreshTimer = null
  }
  if (!expiresAt) return

  const msUntilExpiry = new Date(expiresAt).getTime() - Date.now()
  const msUntilRefresh = msUntilExpiry - PROACTIVE_REFRESH_MS

  if (msUntilRefresh <= 0) {
    // Already inside the refresh window — trigger immediately
    void attemptProactiveRefresh()
    return
  }

  refreshTimer = setTimeout(() => {
    void attemptProactiveRefresh()
  }, msUntilRefresh)
}

async function attemptProactiveRefresh() {
  try {
    const current = useAuthStore.getState().user
    const expiresAt = await renewSession()
    if (current !== useAuthStore.getState().user) return
    const user = useAuthStore.getState().user
    if (user && expiresAt) {
      useAuthStore.getState().setAuth(user, expiresAt)
    }
  } catch {
    // Refresh failed silently — the 401 interceptor in apiClient.ts handles
    // the next actual API call and redirects to /login if the session is gone.
  }
}

const { user: storedUser, expiresAt: storedExpiry } = loadFromStorage()

export const useAuthStore = create<AuthState>((set) => ({
  user: storedUser,
  expiresAt: storedExpiry,
  isAuthenticated: !!storedUser,

  setAuth: (user, expiresAt) => {
    localStorage.setItem(USER_KEY, JSON.stringify(user))
    if (expiresAt) localStorage.setItem(EXPIRES_KEY, expiresAt)
    else localStorage.removeItem(EXPIRES_KEY)
    set({ user, expiresAt: expiresAt ?? null, isAuthenticated: true })
    scheduleProactiveRefresh(expiresAt)
  },

  clearAuth: () => {
    if (refreshTimer) {
      clearTimeout(refreshTimer)
      refreshTimer = null
    }
    localStorage.removeItem(USER_KEY)
    localStorage.removeItem(EXPIRES_KEY)
    localStorage.removeItem('sd_token')
    discardDrafts()
    set({ user: null, expiresAt: null, isAuthenticated: false })
  },
}))

// Bootstrap the refresh timer on page load if we have a stored session
scheduleProactiveRefresh(storedExpiry)

function discardDrafts() {
  for (const key of Object.keys(sessionStorage)) {
    if (key.startsWith('sd:draft:')) sessionStorage.removeItem(key)
  }
}

// A cookie session belongs to all tabs. Never leave a previous user's workspace on screen.
window.addEventListener('storage', (event) => {
  if (event.key !== USER_KEY && event.key !== null) return
  const incoming = loadFromStorage().user
  const current = useAuthStore.getState().user
  if (
    incoming?.id !== current?.id ||
    incoming?.organizationId !== current?.organizationId ||
    incoming?.role !== current?.role
  ) {
    discardDrafts()
    window.location.reload()
  }
})
