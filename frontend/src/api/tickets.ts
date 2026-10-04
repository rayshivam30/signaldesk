import { apiClient } from './client'
import type {
  ApiResponse,
  PagedResult,
  TicketDto,
  TicketMessageDto,
  AiRunDto,
} from '@/types'
import type { TicketStatus, TicketPriority, MessageType } from '@/types'

export interface GetTicketsParams {
  page?: number
  pageSize?: number
  status?: TicketStatus
  priority?: TicketPriority
  assignedAgentId?: string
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

export const ticketsApi = {
  list: (params: GetTicketsParams = {}) =>
    apiClient.get<PagedResult<TicketDto>>('/tickets', { params }),

  getById: (id: string) =>
    apiClient.get<ApiResponse<TicketDto>>(`/tickets/${id}`),

  getMessages: (id: string) =>
    apiClient.get<ApiResponse<TicketMessageDto[]>>(`/tickets/${id}/messages`),

  getAiRuns: (id: string) =>
    apiClient.get<ApiResponse<AiRunDto[]>>(`/tickets/${id}/ai-runs`),

  create: (data: CreateTicketPayload, idempotencyKey = crypto.randomUUID()) =>
    apiClient.post<ApiResponse<TicketDto>>('/tickets', data, { headers: { 'Idempotency-Key': idempotencyKey } }),

  assign: (id: string, data: AssignTicketPayload) =>
    apiClient.put<ApiResponse<TicketDto>>(`/tickets/${id}/assignment`, data),

  start: (id: string) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/start`),

  addMessage: (id: string, data: AddMessagePayload) =>
    apiClient.post<ApiResponse<TicketMessageDto>>(`/tickets/${id}/messages`, data),

  resolve: (id: string, data: ResolveTicketPayload) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/resolve`, data),

  escalate: (id: string, data: EscalateTicketPayload) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/escalate`, data),

  reopen: (id: string, data: ReopenTicketPayload) =>
    apiClient.post<ApiResponse<TicketDto>>(`/tickets/${id}/reopen`, data),

  search: (query: string, params: GetTicketsParams = {}) =>
    apiClient.get<PagedResult<TicketDto>>('/tickets/search', { params: { q: query, ...params } }),
}
