import { create } from 'zustand'
import type { UserSummary } from '@/types'

interface AuthState {
  token: string | null
  user: UserSummary | null
  isAuthenticated: boolean
  setAuth: (token: string, user: UserSummary) => void
  clearAuth: () => void
}

const TOKEN_KEY = 'sd_token'
const USER_KEY = 'sd_user'

const loadFromStorage = (): { token: string | null; user: UserSummary | null } => {
  try {
    const token = localStorage.getItem(TOKEN_KEY)
    const raw = localStorage.getItem(USER_KEY)
    const user = raw ? (JSON.parse(raw) as UserSummary) : null
    return { token, user }
  } catch {
    return { token: null, user: null }
  }
}

const { token: storedToken, user: storedUser } = loadFromStorage()

export const useAuthStore = create<AuthState>((set) => ({
  token: storedToken,
  user: storedUser,
  isAuthenticated: !!storedToken,

  setAuth: (token, user) => {
    localStorage.setItem(TOKEN_KEY, token)
    localStorage.setItem(USER_KEY, JSON.stringify(user))
    set({ token, user, isAuthenticated: true })
  },

  clearAuth: () => {
    localStorage.removeItem(TOKEN_KEY)
    localStorage.removeItem(USER_KEY)
    set({ token: null, user: null, isAuthenticated: false })
  },
}))
