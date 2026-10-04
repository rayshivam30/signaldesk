import { apiClient } from './client'

export interface PortalTicket {
  id: string
  ticketNumber: number
  subject: string
  description?: string
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  messages?: Array<{ id: string; senderType: string; body: string; createdAt: string }>
}

export const portalApi = {
  list: () => apiClient.get<PortalTicket[]>('/portal/tickets'),
  get: (id: string) => apiClient.get<PortalTicket>(`/portal/tickets/${id}`),
  create: (data: { subject: string; description: string; priority: string }) => apiClient.post<PortalTicket>('/portal/tickets', data),
  reply: (id: string, body: string) => apiClient.post(`/portal/tickets/${id}/messages`, { body }),
}
