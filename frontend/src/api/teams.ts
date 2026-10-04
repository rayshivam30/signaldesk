import { apiClient } from './client'
import type { ApiResponse, TeamDto } from '@/types'

export interface CreateTeamPayload {
  name: string
  description: string
}

export const teamsApi = {
  list: () => apiClient.get<ApiResponse<TeamDto[]>>('/teams'),

  create: (data: CreateTeamPayload) =>
    apiClient.post<ApiResponse<TeamDto>>('/teams', data),
}
