import { apiClient } from './client'

export interface TicketAttachment {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  createdAt: string
}

export const attachmentsApi = {
  list: (ticketId: string) => apiClient.get<TicketAttachment[]>(`/tickets/${ticketId}/attachments`),
  upload: (ticketId: string, file: File) => {
    const form = new FormData()
    form.append('file', file)
    return apiClient.post<TicketAttachment>(`/tickets/${ticketId}/attachments`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
  },
  download: (ticketId: string, attachmentId: string) =>
    apiClient.get<Blob>(`/tickets/${ticketId}/attachments/${attachmentId}`, { responseType: 'blob' }),
}
