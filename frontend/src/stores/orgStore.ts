/**
 * Lightweight org-settings store.
 *
 * Timezone is fetched once per session after login and used by
 * formatDateTimeInZone() so SLA deadlines display in the org's
 * local timezone rather than the agent's browser zone.
 *
 * Usage:
 *   const tz = useOrgStore(state => state.timezone)
 *   formatDateTimeInZone(deadline, tz)
 */
import { create } from 'zustand'
import { orgSettingsApi } from '@/api/orgSettings'

let generation = 0
interface OrgState {
  reset: () => void
  name: string
  timezone: string
  loaded: boolean
  fetchSettings: () => Promise<void>
  setTimezone: (tz: string) => void
}

export const useOrgStore = create<OrgState>((set) => ({
  reset: () => {
    generation++
    set({ name: '', timezone: 'UTC', loaded: false })
  },
  name: '',
  timezone: 'UTC',
  loaded: false,

  fetchSettings: async () => {
    const current = ++generation
    try {
      const res = await orgSettingsApi.get()
      if (current === generation) set({ name: res.data.name, timezone: res.data.timezone, loaded: true })
    } catch {
      // Non-fatal — fall back to browser local time
      if (current === generation) set({ loaded: true })
    }
  },

  setTimezone: (tz) => set({ timezone: tz }),
}))
