import { apiClient } from './client'
import type { AuthResponse, MeResponse } from '@/types'

export interface RegisterOrganizationPayload {
  organizationName: string
  organizationSlug: string
  fullName: string
  email: string
  password: string
}

export interface LoginPayload {
  organizationSlug: string
  email: string
  password: string
  mfaCode?: string
}

export interface CreateUserPayload {
  fullName: string
  email: string
  password: string
  role: string
  customerId?: string
}

export const authApi = {
  registerOrganization: (data: RegisterOrganizationPayload) =>
    apiClient.post<AuthResponse>('/auth/register-organization', data),
  logout: () => apiClient.post('/auth/logout'),
  logoutAll: () => apiClient.post('/auth/logout-all'),

  login: (data: LoginPayload) =>
    apiClient.post<AuthResponse>('/auth/login', data),

  me: () => apiClient.get<MeResponse>('/auth/me'),

  createUser: (data: CreateUserPayload) =>
    apiClient.post('/organization/users', data),
  inviteUser: (data: Omit<CreateUserPayload, 'password'>) => apiClient.post('/organization/users/invite', data),
  forgotPassword: (organizationSlug: string, email: string) => apiClient.post('/auth/forgot-password', { organizationSlug, email }),
  setPassword: (token: string, password: string) => apiClient.post('/auth/set-password', { token, password }),
  setupMfa: () => apiClient.post<{ secret: string; otpauthUri: string }>('/auth/mfa/setup'),
  mfaStatus: () => apiClient.get<{ enabled: boolean }>('/auth/mfa/status'),
  confirmMfa: (code: string) => apiClient.post('/auth/mfa/confirm', { code }),
  disableMfa: (code: string) => apiClient.post('/auth/mfa/disable', { code }),
}
