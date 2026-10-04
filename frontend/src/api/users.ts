import { apiClient } from './client'
import type { ApiResponse, UserDto } from '@/types'

export const usersApi = {
  list: () => apiClient.get<ApiResponse<UserDto[]>>('/organization/users'),
}
