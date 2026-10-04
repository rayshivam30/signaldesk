import { apiClient } from './client'
import type { ApiResponse, NotificationDto } from '@/types'

export const notificationsApi = {
  list: () => apiClient.get<ApiResponse<NotificationDto[]>>('/notifications'),
  markRead: (id: string) => apiClient.put<ApiResponse<NotificationDto>>(`/notifications/${id}/read`),
}
