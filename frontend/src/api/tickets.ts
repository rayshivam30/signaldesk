import { apiClient } from './client'
import type { ApiResponse, PagedResult, TicketDto, TicketMessageDto, AiRunDto } from '@/types'
import type { TicketStatus, TicketPriority, MessageType } from '@/types'

export interface GetTicketsParams {
  page?: number
  pageSize?: number
  status?: TicketStatus
  priority?: TicketPriority
  assignedAgentId?: string
  view?: string
  since?: string
  teamId?: string
  search?: string
}

export interface CreateTicketPayload {
  customerId: string
  subject: string
  description: string
  priority: TicketPriority
}

export interface AssignTicketPayload {
  agentId?: string | null
  teamId?: string | null
}

export interface AddMessagePayload {
  messageType: MessageType
  body: string
}

export interface ResolveTicketPayload {
  resolutionCategory: string
  resolutionNotes: string
}

export interface EscalateTicketPayload {
  reason: string
}

export interface ReopenTicketPayload {
  reason: string
}

function versionHeaders(version?: number) {
  return version == null ? {} : { 'If-Match': '"' + version + '"' }
}

export const ticketsApi = {
  list: (params: GetTicketsParams = {}) => apiClient.get<PagedResult<TicketDto>>('/tickets', { params }),

  getById: (id: string) => apiClient.get<ApiResponse<TicketDto>>(`/tickets/${id}`),

  getMessages: (id: string) => apiClient.get<ApiResponse<TicketMessageDto[]>>(`/tickets/${id}/messages`),

  getAiRuns: (id: string) => apiClient.get<ApiResponse<AiRunDto[]>>(`/tickets/${id}/ai-runs`),

  create: (data: CreateTicketPayload, idempotencyKey = crypto.randomUUID()) =>
    apiClient.post<ApiResponse<TicketDto>>('/tickets', data, {
      headers: { 'Idempotency-Key': idempotencyKey },
    }),

  assign: (id: string, data: AssignTicketPayload, version?: number) =>
    apiClient.put<ApiResponse<TicketDto>>(`/tickets/${id}/assignment`, data, {
      headers: versionHeaders(version),
    }),

  start: (id: string, version?: number) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/start`, null, {
      headers: versionHeaders(version),
    }),

  addMessage: (id: string, data: AddMessagePayload, key: string) =>
    apiClient.post<ApiResponse<TicketMessageDto>>(`/tickets/${id}/messages`, data, {
      headers: { 'Idempotency-Key': key },
    }),

  resolve: (id: string, data: ResolveTicketPayload, version?: number) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/resolve`, data, {
      headers: versionHeaders(version),
    }),

  escalate: (id: string, data: EscalateTicketPayload, version?: number) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/escalate`, data, {
      headers: versionHeaders(version),
    }),

  reopen: (id: string, data: ReopenTicketPayload, version?: number) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/reopen`, data, {
      headers: versionHeaders(version),
    }),

  search: (query: string, params: GetTicketsParams = {}) =>
    apiClient.get<PagedResult<TicketDto>>('/tickets/search', { params: { q: query, ...params } }),
}
