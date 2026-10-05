import { apiClient } from './client'

export interface FailedOutboxMessage {
  id: string
  eventType: string
  aggregateType: string
  aggregateId: string
  correlationId: string
  retryCount: number
  createdAt: string
}

export interface ReplayOutboxRequest {
  expectedEventType: string
  expectedCorrelationId: string
}

export const outboxApi = {
  getFailed: () => apiClient.get<FailedOutboxMessage[]>('/admin/outbox/failed'),
  replay: (id: string, data: ReplayOutboxRequest) =>
    apiClient.post<{ id: string; status: string }>(`/admin/outbox/${id}/replay`, data),
}
