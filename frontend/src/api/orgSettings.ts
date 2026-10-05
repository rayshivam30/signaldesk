import { apiClient } from './client'

export interface OrgSettingsDto {
  name: string
  timezone: string
}

export const orgSettingsApi = {
  get: () => apiClient.get<OrgSettingsDto>('/organization/settings'),
  patch: (timezone: string) =>
    apiClient.patch<OrgSettingsDto>('/organization/settings', { timezone }),
}
