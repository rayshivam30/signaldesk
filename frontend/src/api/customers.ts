import { apiClient } from './client'
import type { ApiResponse, PagedResult, CustomerDto } from '@/types'

export interface GetCustomersParams {
  page?: number
  pageSize?: number
  email?: string
}

export interface CreateCustomerPayload {
  name: string
  email: string
  company: string
  tier: string
}

export const customersApi = {
  list: (params: GetCustomersParams = {}) =>
    apiClient.get<PagedResult<CustomerDto>>('/customers', { params }),

  create: (data: CreateCustomerPayload) =>
    apiClient.post<ApiResponse<CustomerDto>>('/customers', data),
}
