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

interface OrgState {
  name: string
  timezone: string
  loaded: boolean
  fetchSettings: () => Promise<void>
  setTimezone: (tz: string) => void
}

export const useOrgStore = create<OrgState>((set) => ({
  name: '',
  timezone: 'UTC',
  loaded: false,

  fetchSettings: async () => {
    try {
      const res = await orgSettingsApi.get()
      set({ name: res.data.name, timezone: res.data.timezone, loaded: true })
    } catch {
      // Non-fatal — fall back to browser local time
      set({ loaded: true })
    }
  },

  setTimezone: (tz) => set({ timezone: tz }),
}))
