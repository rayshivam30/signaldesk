import { apiClient } from './client'
import type { ApiResponse, KnowledgeArticleDto, PagedResult } from '@/types'

export interface KnowledgeArticlePayload {
  title: string
  category: string
  content: string
}

export interface KnowledgeListParams {
  page?: number
  pageSize?: number
  status?: string
  category?: string
  search?: string
}

export const knowledgeApi = {
  list: (params: KnowledgeListParams = {}) =>
    apiClient.get<PagedResult<KnowledgeArticleDto>>('/knowledge', { params }),
  search: (query: string, topK = 10) =>
    apiClient.get<ApiResponse<KnowledgeArticleDto[]>>('/knowledge/search', { params: { q: query, topK } }),
  getById: (id: string) =>
    apiClient.get<ApiResponse<KnowledgeArticleDto>>(`/knowledge/${id}`),
  create: (payload: KnowledgeArticlePayload) =>
    apiClient.post<ApiResponse<KnowledgeArticleDto>>('/knowledge', payload),
  update: (id: string, payload: KnowledgeArticlePayload) =>
    apiClient.put<ApiResponse<KnowledgeArticleDto>>(`/knowledge/${id}`, payload),
  publish: (id: string) =>
    apiClient.post<ApiResponse<KnowledgeArticleDto>>(`/knowledge/${id}/publish`),
  archive: (id: string) =>
    apiClient.post<ApiResponse<KnowledgeArticleDto>>(`/knowledge/${id}/archive`),
}
