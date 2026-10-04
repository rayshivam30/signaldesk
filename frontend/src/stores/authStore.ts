import { create } from 'zustand'
import type { UserSummary } from '@/types'

interface AuthState {
  user: UserSummary | null
  expiresAt: string | null    // ISO string, stored so expiry banner can show
  isAuthenticated: boolean
  setAuth: (user: UserSummary, expiresAt?: string) => void
  clearAuth: () => void
}

const USER_KEY     = 'sd_user'
const EXPIRES_KEY  = 'sd_expires'

const loadFromStorage = (): { user: UserSummary | null; expiresAt: string | null } => {
  try {
    const raw       = localStorage.getItem(USER_KEY)
    const expiresAt = localStorage.getItem(EXPIRES_KEY)
    const user      = raw ? (JSON.parse(raw) as UserSummary) : null

    // Remove tokens written by earlier versions; authentication now uses httpOnly cookies.
    localStorage.removeItem('sd_token')
    return { user, expiresAt }
  } catch {
    return { user: null, expiresAt: null }
  }
}

const { user: storedUser, expiresAt: storedExpiry } = loadFromStorage()

export const useAuthStore = create<AuthState>((set) => ({
  user:            storedUser,
  expiresAt:       storedExpiry,
  isAuthenticated: !!storedUser,

  setAuth: (user, expiresAt) => {
    localStorage.setItem(USER_KEY, JSON.stringify(user))
    if (expiresAt) localStorage.setItem(EXPIRES_KEY, expiresAt)
    else           localStorage.removeItem(EXPIRES_KEY)
    set({ user, expiresAt: expiresAt ?? null, isAuthenticated: true })
  },

  clearAuth: () => {
    localStorage.removeItem(USER_KEY)
    localStorage.removeItem(EXPIRES_KEY)
    localStorage.removeItem('sd_token')
    set({ user: null, expiresAt: null, isAuthenticated: false })
  },
}))
