import { apiClient } from './client'

export interface PortalTicket {
  id: string
  ticketNumber: number
  subject: string
  description?: string
  rating?: string | null
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  messages?: Array<{ id: string; senderType: string; body: string; createdAt: string }>
}

export const portalApi = {
  list: (page: number) =>
    apiClient.get<PortalTicket[]>('/portal/tickets', { params: page > 1 ? { page } : {} }),
  get: (id: string) => apiClient.get<PortalTicket>(`/portal/tickets/${id}`),
  create: (data: { subject: string; description: string; priority: string }, key: string) =>
    apiClient.post<PortalTicket>('/portal/tickets', data, { headers: { 'Idempotency-Key': key } }),
  reply: (id: string, body: string, key: string) =>
    apiClient.post(`/portal/tickets/${id}/messages`, { body }, { headers: { 'Idempotency-Key': key } }),
  rate: (id: string, score: number) => apiClient.post('/portal/tickets/' + id + '/rating', { score }),
  upload: (id: string, file: File) => {
    const data = new FormData()
    data.append('file', file)
    return apiClient.post('/portal/tickets/' + id + '/attachments', data, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
  },
}
