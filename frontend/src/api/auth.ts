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
}

export interface CreateUserPayload {
  fullName: string
  email: string
  password: string
  role: string
}

export const authApi = {
  registerOrganization: (data: RegisterOrganizationPayload) =>
    apiClient.post<AuthResponse>('/auth/register-organization', data),

  login: (data: LoginPayload) =>
    apiClient.post<AuthResponse>('/auth/login', data),

  me: () => apiClient.get<MeResponse>('/auth/me'),

  createUser: (data: CreateUserPayload) =>
    apiClient.post('/organization/users', data),
}
