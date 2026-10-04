import { apiClient } from './client'
import type { ApiResponse, SlaPolicyDto } from '@/types'

export const slaApi = {
  listPolicies: () => apiClient.get<ApiResponse<SlaPolicyDto[]>>('/organization/sla-policies'),
  updatePolicy: (policy: SlaPolicyDto) => apiClient.put<ApiResponse<SlaPolicyDto>>(
    `/organization/sla-policies/${policy.customerTier}/${policy.priority}`,
    { firstResponseMinutes: policy.firstResponseMinutes, resolutionMinutes: policy.resolutionMinutes },
  ),
}
