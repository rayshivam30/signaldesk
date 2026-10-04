import { apiClient } from './client'

export interface AnalyticsOverview {
  from: string
  to: string
  totalTickets: number
  byStatus: Array<{ status: string; count: number }>
  dailyVolume: Array<{ date: string; count: number }>
  slaHitRate: number | null
  resolvedWithSlaCount: number
  averageFirstResponseMinutes: number | null
  agentLoad: Array<{ agentId: string; agentName: string; count: number }>
}

export const analyticsApi = {
  overview: (from: string, to: string) =>
    apiClient.get<AnalyticsOverview>('/analytics/overview', { params: { from, to } }),
}
