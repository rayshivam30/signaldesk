import { apiClient } from './client'
import type { ApiResponse, UserDto } from '@/types'

export const usersApi = {
  list: () => apiClient.get<ApiResponse<UserDto[]>>('/organization/users'),
  resendInvite: (id: string) => apiClient.post(`/organization/users/${id}/resend-invite`),
}
